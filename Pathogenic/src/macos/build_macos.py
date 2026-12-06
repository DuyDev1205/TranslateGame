import base64
import glob
import io
import json
import os
import plistlib
import struct
import sys
import zipfile
from PIL import Image, ImageDraw

sys.stdout.reconfigure(encoding="utf-8")

MAC_SRC_DIR = os.path.dirname(os.path.abspath(__file__))
SRC_DIR = os.path.dirname(MAC_SRC_DIR)
GAME_DIR = os.path.dirname(SRC_DIR)
ASSETS_DIR = os.path.join(SRC_DIR, "assets")
MOD_CFG_PATH = os.path.join(SRC_DIR, "mod", "update_config.json")
RELEASE_DIR = os.path.join(GAME_DIR, "release")

APP_BUNDLE_NAME = "Pathogenic VietHoa Installer.app"


def load_highres_icon(fallback_path: str) -> Image.Image:
    pck = r"D:\Steam\steamapps\common\Pathogenic\pathogenic.pck"
    if os.path.exists(pck):
        try:
            with open(pck, "rb") as f:
                if f.read(4) == b"GDPC":
                    f.seek(24)
                    file_base = struct.unpack("<Q", f.read(8))[0]
                    dir_offset = struct.unpack("<Q", f.read(8))[0]
                    f.seek(dir_offset)
                    count = struct.unpack("<I", f.read(4))[0]
                    for _ in range(count):
                        plen = struct.unpack("<I", f.read(4))[0]
                        path = f.read(plen).rstrip(b"\x00").decode("utf-8", errors="replace")
                        offset, size = struct.unpack("<QQ", f.read(16))
                        f.read(20)
                        if path == "gfx/icon_1024.jpg":
                            f.seek(offset + file_base)
                            return Image.open(io.BytesIO(f.read(size))).convert("RGBA")
        except Exception:
            pass
    return Image.open(fallback_path).convert("RGBA")


def make_rounded_icns(src_img_path: str, out_icns_path: str) -> bytes:
    base = load_highres_icon(src_img_path)
    chunks = []
    for tag, size in [(b"ic07", 128), (b"ic08", 256), (b"ic09", 512)]:
        canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        pad = int(round(size * 0.08))
        inner = size - 2 * pad
        resized = base.resize((inner, inner), Image.Resampling.LANCZOS)

        mask = Image.new("L", (inner, inner), 0)
        draw = ImageDraw.Draw(mask)
        radius = int(round(inner * 0.22))
        draw.rounded_rectangle([0, 0, inner - 1, inner - 1], radius=radius, fill=255)
        canvas.paste(resized, (pad, pad), mask)

        buf = io.BytesIO()
        canvas.save(buf, format="PNG", optimize=True)
        png_bytes = buf.getvalue()
        chunks.append(tag + struct.pack(">I", 8 + len(png_bytes)) + png_bytes)

    body = b"".join(chunks)
    icns_bytes = b"icns" + struct.pack(">I", 8 + len(body)) + body
    with open(out_icns_path, "wb") as f:
        f.write(icns_bytes)
    return icns_bytes


def read_unix_lf(path: str) -> bytes:
    with open(path, "rb") as f:
        raw = f.read()
    return raw.replace(b"\r\n", b"\n").replace(b"\r", b"\n")


def png_to_data_uri(path: str) -> str:
    with open(path, "rb") as f:
        b64 = base64.b64encode(f.read()).decode("ascii")
    return f"data:image/png;base64,{b64}"


def add_unix_file(zf: zipfile.ZipFile, arcname: str, data: bytes, mode: int = 0o100644):
    zi = zipfile.ZipInfo(arcname)
    zi.create_system = 3
    zi.compress_type = zipfile.ZIP_DEFLATED
    zi.external_attr = (mode & 0xFFFF) << 16
    zf.writestr(zi, data)


def add_unix_dir(zf: zipfile.ZipFile, arcname: str):
    if not arcname.endswith("/"):
        arcname += "/"
    zi = zipfile.ZipInfo(arcname)
    zi.create_system = 3
    zi.compress_type = zipfile.ZIP_STORED
    zi.external_attr = (0o040755 << 16) | 0x10
    zf.writestr(zi, b"")


def build_macos_package():
    with open(MOD_CFG_PATH, "r", encoding="utf-8") as f:
        cfg = json.load(f)
    ver = cfg["version"]

    mod_zip_path = os.path.join(RELEASE_DIR, "bryan-vietnamese.zip")
    guide_path = os.path.join(RELEASE_DIR, "HUONG_DAN_CAI_DAT.txt")
    info_plist_path = os.path.join(MAC_SRC_DIR, "Info.plist")
    launcher_sh_path = os.path.join(MAC_SRC_DIR, "PathogenicVietHoa.sh")
    ui_jxa_path = os.path.join(MAC_SRC_DIR, "ui_mac.jxa")
    ui_html_path = os.path.join(MAC_SRC_DIR, "ui.html")
    icon_card_path = os.path.join(ASSETS_DIR, "icon_card.png")
    logo_banner_path = os.path.join(ASSETS_DIR, "logo_banner.png")

    for req in [mod_zip_path, guide_path, info_plist_path, launcher_sh_path, ui_jxa_path, ui_html_path, icon_card_path, logo_banner_path]:
        if not os.path.exists(req):
            raise FileNotFoundError(f"Missing required file: {req}")

    # Stamp dynamic version into Info.plist
    parsed_plist = plistlib.loads(read_unix_lf(info_plist_path))
    parsed_plist["CFBundleVersion"] = ver
    parsed_plist["CFBundleShortVersionString"] = ver
    plist_bytes = plistlib.dumps(parsed_plist, fmt=plistlib.FMT_XML)
    assert parsed_plist["CFBundleExecutable"] == "PathogenicVietHoa"
    assert parsed_plist["CFBundleIconFile"] == "AppIcon"

    icns_out = os.path.join(ASSETS_DIR, "AppIcon.icns")
    icns_bytes = make_rounded_icns(icon_card_path, icns_out)
    print(f"Generated AppIcon.icns: {len(icns_bytes):,} bytes")

    ui_html_str = read_unix_lf(ui_html_path).decode("utf-8")
    ui_html_str = ui_html_str.replace("__APP_VERSION__", ver)
    ui_html_str = ui_html_str.replace("__ICON_DATA_URI__", png_to_data_uri(icon_card_path))
    ui_html_str = ui_html_str.replace("__LOGO_DATA_URI__", png_to_data_uri(logo_banner_path))
    ui_html_bytes = ui_html_str.encode("utf-8")

    launcher_bytes = read_unix_lf(launcher_sh_path)
    jxa_bytes = read_unix_lf(ui_jxa_path)
    cfg_bytes = read_unix_lf(MOD_CFG_PATH)
    guide_bytes = read_unix_lf(guide_path)
    with open(mod_zip_path, "rb") as f:
        mod_bytes = f.read()

    assert b"\r" not in launcher_bytes
    assert b"\r" not in jxa_bytes

    # Remove older versioned macOS zips cleanly
    for old_zip in glob.glob(os.path.join(RELEASE_DIR, "Pathogenic_VietHoa_macOS_v*.zip")):
        os.remove(old_zip)

    out_zip = os.path.join(RELEASE_DIR, f"Pathogenic_VietHoa_macOS_v{ver}.zip")
    os.makedirs(RELEASE_DIR, exist_ok=True)
    with zipfile.ZipFile(out_zip, "w") as zf:
        add_unix_dir(zf, f"{APP_BUNDLE_NAME}/")
        add_unix_dir(zf, f"{APP_BUNDLE_NAME}/Contents/")
        add_unix_dir(zf, f"{APP_BUNDLE_NAME}/Contents/MacOS/")
        add_unix_dir(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/")

        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Info.plist", plist_bytes, mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/PkgInfo", b"APPL????", mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/MacOS/PathogenicVietHoa", launcher_bytes, mode=0o100755)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/ui_mac.jxa", jxa_bytes, mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/ui.html", ui_html_bytes, mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/update_config.json", cfg_bytes, mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/AppIcon.icns", icns_bytes, mode=0o100644)
        add_unix_file(zf, f"{APP_BUNDLE_NAME}/Contents/Resources/bryan-vietnamese.zip", mod_bytes, mode=0o100644)

        add_unix_file(zf, "HUONG_DAN_CAI_DAT.txt", guide_bytes, mode=0o100644)

    print(f"Built macOS v{ver} package: {out_zip} ({os.path.getsize(out_zip):,} bytes)")


if __name__ == "__main__":
    build_macos_package()

import hashlib
import json
import os
import struct
import sys
import zipfile

sys.stdout.reconfigure(encoding="utf-8")

MOD_SRC_DIR = os.path.dirname(os.path.abspath(__file__))
SRC_DIR = os.path.dirname(MOD_SRC_DIR)
GAME_DIR = os.path.dirname(SRC_DIR)
RELEASE_DIR = os.path.join(GAME_DIR, "release")

MOD_NAMESPACE = "bryan"
MOD_NAME = "vietnamese"
MOD_ID = f"{MOD_NAMESPACE}-{MOD_NAME}"

STRING_TABLE = [
    "resource_local_to_scene",
    "resource_name",
    "messages",
    "locale",
    "plural_rules_override",
    "hash_table",
    "bucket_table",
    "strings",
    "script",
]


def read_rsrc_string(buf: bytes, pos: int):
    slen = struct.unpack_from("<I", buf, pos)[0]
    pos += 4
    s = buf[pos : pos + slen].rstrip(b"\x00").decode("utf-8", errors="replace")
    return s, pos + slen


def pack_rsrc_string(s: str) -> bytes:
    raw = s.encode("utf-8") + b"\x00"
    return struct.pack("<I", len(raw)) + raw


def parse_rsrc_translation(data: bytes):
    assert data[:4] == b"RSRC", f"Bad RSRC magic: {data[:4]}"
    pos = 24
    _, pos = read_rsrc_string(data, pos)
    _, flags, uid = struct.unpack_from("<QIq", data, pos)
    pos += 20 + 44

    sc = struct.unpack_from("<I", data, pos)[0]
    pos += 4
    st = []
    for _ in range(sc):
        s, pos = read_rsrc_string(data, pos)
        st.append(s)

    ec = struct.unpack_from("<I", data, pos)[0]
    pos += 4
    for _ in range(ec):
        _, pos = read_rsrc_string(data, pos)
        _, pos = read_rsrc_string(data, pos)
        if flags & 4:
            pos += 8

    ic = struct.unpack_from("<I", data, pos)[0]
    pos += 4
    irs = []
    for _ in range(ic):
        p, pos = read_rsrc_string(data, pos)
        off = struct.unpack_from("<Q", data, pos)[0]
        pos += 8
        irs.append((p, off))

    props = {}
    for _, off in irs:
        pos = off
        _, pos = read_rsrc_string(data, pos)
        pc = struct.unpack_from("<I", data, pos)[0]
        pos += 4
        for _ in range(pc):
            ni, vt = struct.unpack_from("<II", data, pos)
            pos += 8
            if vt == 1:
                val = None
            elif vt == 5:
                rl = struct.unpack_from("<I", data, pos)[0]
                pos += 4
                val = data[pos : pos + rl].rstrip(b"\x00").decode("utf-8", errors="replace")
                pos += rl
            elif vt == 31:
                bl = struct.unpack_from("<I", data, pos)[0]
                pos += 4
                val = data[pos : pos + bl]
                pos += bl + ((4 - bl % 4) % 4)
            elif vt == 32:
                cnt = struct.unpack_from("<I", data, pos)[0]
                pos += 4
                val = struct.unpack_from(f"<{cnt}i", data, pos)
                pos += cnt * 4
            else:
                raise ValueError(f"Unsupported vtype {vt}")
            props[st[ni]] = val
    return uid, props


def patch_translation_rsrc(orig_rsrc: bytes, overrides_by_idx: dict, local_name: str) -> bytes:
    uid, props = parse_rsrc_translation(orig_rsrc)
    locale = props.get("locale", "vi")
    hash_table = list(props["hash_table"])
    orig_bt = list(props["bucket_table"])
    orig_sb = props["strings"]

    new_bt = []
    new_sb = bytearray()
    pos = 0
    idx = 0
    patched_count = 0
    while pos < len(orig_bt):
        bsz = orig_bt[pos]
        bfunc = orig_bt[pos + 1]
        pos += 2
        new_bt.append(bsz)
        new_bt.append(bfunc)
        for _ in range(bsz):
            kh, so, cs, us = orig_bt[pos : pos + 4]
            pos += 4
            assert cs == us, f"Expected uncompressed UTF-8 in vi.translation at idx={idx}"
            if str(idx) in overrides_by_idx:
                txt = overrides_by_idx[str(idx)]
                encoded = txt.encode("utf-8") + b"\x00"
                patched_count += 1
            else:
                encoded = orig_sb[so : so + cs]
            new_off = len(new_sb)
            new_sb.extend(encoded)
            new_bt.extend([kh, new_off, len(encoded), len(encoded)])
            idx += 1

    out = bytearray()
    out.extend(b"RSRC")
    out.extend(struct.pack("<5I", 0, 0, 4, 7, 6))
    out.extend(pack_rsrc_string("OptimizedTranslation"))
    out.extend(struct.pack("<QIq", 0, 3, uid))
    out.extend(b"\x00" * 44)

    out.extend(struct.pack("<I", len(STRING_TABLE)))
    for s in STRING_TABLE:
        out.extend(pack_rsrc_string(s))

    out.extend(struct.pack("<I", 0))
    out.extend(struct.pack("<I", 1))
    out.extend(pack_rsrc_string(f"local://{local_name}"))
    off_pos = len(out)
    out.extend(struct.pack("<Q", 0))
    struct.pack_into("<Q", out, off_pos, len(out))

    out.extend(pack_rsrc_string("OptimizedTranslation"))
    out.extend(struct.pack("<I", 5))

    out.extend(struct.pack("<II", 3, 5))
    out.extend(pack_rsrc_string(locale))

    out.extend(struct.pack("<III", 5, 32, len(hash_table)))
    out.extend(struct.pack(f"<{len(hash_table)}i", *hash_table))

    out.extend(struct.pack("<III", 6, 32, len(new_bt)))
    out.extend(struct.pack(f"<{len(new_bt)}i", *new_bt))

    out.extend(struct.pack("<III", 7, 31, len(new_sb)))
    out.extend(new_sb)
    pad = (4 - (len(new_sb) % 4)) % 4
    if pad:
        out.extend(b"\x00" * pad)

    out.extend(struct.pack("<II", 8, 1))
    out.extend(b"RSRC")

    # Round-trip verify
    _, check_props = parse_rsrc_translation(bytes(out))
    assert check_props["locale"] == "vi"
    assert len(check_props["bucket_table"]) == len(orig_bt)
    print(f"  Patched {local_name}: {idx} strings total, {patched_count} updated.")
    return bytes(out)


def render_mod_main_gd(version: str, version_check_url: str) -> str:
    return f'''extends Node

const MOD_DIR := "{MOD_ID}"
const LOG_NAME := "{MOD_ID}:Main"
const MOD_VERSION := "{version}"
const VERSION_CHECK_URL := "{version_check_url}"
const STEAM_APP_ID := "3808690"
const OPENTYPE_WGHT := 2003265652

var mod_dir_path := ""
var extensions_dir_path := ""
var translations_dir_path := ""

var _tr_main: Translation = null
var _tr_menus: Translation = null

var _teko_font: FontFile = null
var _exo2_font: FontFile = null
var _orig_teko_data: PackedByteArray = PackedByteArray()
var _vi_teko_data: PackedByteArray = PackedByteArray()
var _orig_teko_fallbacks: Array[Font] = []
var _vi_font_active := false
var _patched_fvs: Array[WeakRef] = []
var _patched_controls: Array[WeakRef] = []

var _update_http: HTTPRequest = null
var _download_http: HTTPRequest = null
var _update_overlay: CanvasLayer = null
var _pending_remote: Dictionary = {{}}
var _status_label: Label = null
var _update_btn: Button = null


func _init() -> void:
	ModLoaderLog.info("Init Vietnamese localization mod v%s" % MOD_VERSION, LOG_NAME)
	mod_dir_path = ModLoaderMod.get_unpacked_dir().path_join(MOD_DIR)

	install_script_extensions()
	add_translations()


func install_script_extensions() -> void:
	extensions_dir_path = mod_dir_path.path_join("extensions")
	ModLoaderMod.install_script_extension(extensions_dir_path.path_join("scn/ui/options_menu.gd"))


func add_translations() -> void:
	translations_dir_path = mod_dir_path.path_join("translations")
	var main_path := translations_dir_path.path_join("translations.vi.translation")
	var menus_path := translations_dir_path.path_join("menus_translations.vi.translation")
	_tr_main = load(main_path)
	_tr_menus = load(menus_path)
	ModLoaderMod.add_translation(main_path)
	ModLoaderMod.add_translation(menus_path)


func _ready() -> void:
	ModLoaderLog.info("Ready Vietnamese localization mod v%s" % MOD_VERSION, LOG_NAME)
	_setup_vietnamese_fonts()
	call_deferred("_post_ready")


func _post_ready() -> void:
	var signal_bus := get_node_or_null("/root/SignalBus")
	if signal_bus != null and signal_bus.has_signal("language_changed"):
		if not signal_bus.language_changed.is_connected(_apply_font_for_locale):
			signal_bus.language_changed.connect(_apply_font_for_locale)
	var tree := get_tree()
	if tree != null and not tree.node_added.is_connected(_on_node_added):
		tree.node_added.connect(_on_node_added)
	_apply_font_for_locale()
	if not VERSION_CHECK_URL.is_empty():
		_check_remote_version()


func _setup_vietnamese_fonts() -> void:
	var teko_res = load("res://gfx/misc/Teko-VariableFont_wght.ttf")
	var exo2_res = load("res://gfx/misc/Exo2-VariableFont_wght.ttf")
	if teko_res is FontFile and exo2_res is FontFile:
		_teko_font = teko_res
		_exo2_font = exo2_res
		_orig_teko_data = teko_res.data
		_vi_teko_data = exo2_res.data
		_orig_teko_fallbacks = teko_res.fallbacks.duplicate()
		ModLoaderLog.info("Cached Teko (%d bytes) and Exo2 (%d bytes) font data." % [_orig_teko_data.size(), _vi_teko_data.size()], LOG_NAME)
	else:
		ModLoaderLog.warning("Could not load Teko/Exo2 FontFile resources.", LOG_NAME)


func _apply_font_for_locale() -> void:
	if _teko_font == null or _exo2_font == null or _orig_teko_data.is_empty() or _vi_teko_data.is_empty():
		return
	var is_vi := TranslationServer.get_locale().begins_with("vi")

	if is_vi and not _vi_font_active:
		# ONLY mutate _teko_font itself — NEVER iterate _teko_font.get_rids() after adding
		# _exo2_font to fallbacks, because Font.get_rids() includes fallback RIDs and calling
		# TextServer.font_clear_size_cache/font_set_data on them destroys _exo2_font's live atlas!
		_teko_font.data = _vi_teko_data
		_teko_font.clear_cache()
		_teko_font.set_language_support_override("vi", false)
		var fbs: Array[Font] = [_exo2_font]
		for fb in _orig_teko_fallbacks:
			if fb != null and fb != _exo2_font:
				fbs.append(fb)
		_teko_font.fallbacks = fbs
		_teko_font.emit_changed()

		_vi_font_active = true
		var tree := get_tree()
		if tree != null and tree.root != null:
			_walk_and_fix_controls(tree.root, true)
		ModLoaderLog.info("Applied safe Exo2 font override for Teko (font_name='%s', has_A_dot=%s, has_E_circ=%s)." % [
			_teko_font.get_font_name(),
			_teko_font.has_char("Ạ".unicode_at(0)),
			_teko_font.has_char("Ế".unicode_at(0)),
		], LOG_NAME)
	elif not is_vi and _vi_font_active:
		_teko_font.data = _orig_teko_data
		_teko_font.clear_cache()
		_teko_font.remove_language_support_override("vi")
		_teko_font.fallbacks = _orig_teko_fallbacks.duplicate()
		_teko_font.emit_changed()
		_vi_font_active = false
		_restore_patched_font_variations()
		ModLoaderLog.info("Restored original Teko heading font for non-Vietnamese locale.", LOG_NAME)


func _uses_teko_font(f: Font) -> bool:
	var cur := f
	var depth := 0
	while cur != null and depth < 6:
		if cur == _teko_font:
			return true
		if cur is FontVariation:
			cur = (cur as FontVariation).base_font
		else:
			break
		depth += 1
	return false


func _patch_font_variation_for_vi(fv: FontVariation, is_vi: bool) -> void:
	if fv == null:
		return
	var is_teko := _uses_teko_font(fv)
	var has_wide_tracking := fv.spacing_glyph >= 16
	if not is_teko and not has_wide_tracking and not fv.has_meta("vi_fv_patched"):
		return
	if is_vi:
		var changed := false
		if not fv.has_meta("vi_fv_patched"):
			fv.set_meta("vi_fv_patched", true)
			fv.set_meta("vi_orig_spacing_top", fv.spacing_top)
			fv.set_meta("vi_orig_spacing_bottom", fv.spacing_bottom)
			fv.set_meta("vi_orig_spacing_glyph", fv.spacing_glyph)
			fv.set_meta("vi_orig_ot", fv.variation_opentype.duplicate())
			_patched_fvs.append(weakref(fv))
		if is_teko:
			if fv.spacing_top < 0:
				fv.spacing_top = 0
				changed = true
			if fv.spacing_bottom < 0:
				fv.spacing_bottom = 0
				changed = true
		if fv.spacing_glyph >= 16:
			fv.spacing_glyph = 6
			changed = true
			var ot := fv.variation_opentype.duplicate()
			if ot.has(OPENTYPE_WGHT) and int(ot[OPENTYPE_WGHT]) < 300:
				ot[OPENTYPE_WGHT] = 350
				fv.variation_opentype = ot
		if changed:
			fv.emit_changed()
	elif fv.has_meta("vi_fv_patched"):
		fv.spacing_top = int(fv.get_meta("vi_orig_spacing_top"))
		fv.spacing_bottom = int(fv.get_meta("vi_orig_spacing_bottom"))
		fv.spacing_glyph = int(fv.get_meta("vi_orig_spacing_glyph"))
		var orig_ot = fv.get_meta("vi_orig_ot")
		if orig_ot is Dictionary:
			fv.variation_opentype = orig_ot.duplicate()
		fv.emit_changed()


func _restore_patched_font_variations() -> void:
	for wr in _patched_fvs:
		var obj = wr.get_ref()
		if obj is FontVariation:
			_patch_font_variation_for_vi(obj as FontVariation, false)
	for wr in _patched_controls:
		var ctrl = wr.get_ref()
		if ctrl is Control and ctrl.has_meta("vi_orig_clip"):
			(ctrl as Control).clip_contents = bool(ctrl.get_meta("vi_orig_clip"))


func _inspect_control_fonts(ctrl: Control, is_vi: bool) -> void:
	if ctrl == null or _teko_font == null:
		return
	var uses_teko := false
	for font_key in [&"font", &"normal_font", &"bold_font", &"italics_font", &"bold_italics_font"]:
		if ctrl.has_theme_font_override(font_key):
			var f := ctrl.get_theme_font(font_key)
			if f is FontVariation:
				_patch_font_variation_for_vi(f as FontVariation, is_vi)
			if _uses_teko_font(f):
				uses_teko = true
	if ctrl is Label:
		var lbl := ctrl as Label
		if lbl.label_settings != null and lbl.label_settings.font != null:
			var lf := lbl.label_settings.font
			if lf is FontVariation:
				_patch_font_variation_for_vi(lf as FontVariation, is_vi)
			if _uses_teko_font(lf):
				uses_teko = true
	if uses_teko and is_vi:
		if ctrl.name == &"InfoName" or (ctrl is RichTextLabel and not (ctrl as RichTextLabel).scroll_active):
			if not ctrl.has_meta("vi_orig_clip"):
				ctrl.set_meta("vi_orig_clip", ctrl.clip_contents)
				_patched_controls.append(weakref(ctrl))
			ctrl.clip_contents = false


func _on_node_added(node: Node) -> void:
	if _vi_font_active and node is Control:
		_inspect_control_fonts(node as Control, true)


func _walk_and_fix_controls(node: Node, is_vi: bool) -> void:
	if node is Control:
		_inspect_control_fonts(node as Control, is_vi)
	for child in node.get_children():
		_walk_and_fix_controls(child, is_vi)


# --- Mandatory Remote Version Check & In-Game Auto-Updater ---
static func _compare_semver(a: String, b: String) -> int:
	var pa := a.strip_edges().trim_prefix("v").split(".")
	var pb := b.strip_edges().trim_prefix("v").split(".")
	var n := maxi(pa.size(), pb.size())
	for i in range(n):
		var va := int(pa[i]) if i < pa.size() else 0
		var vb := int(pb[i]) if i < pb.size() else 0
		if va != vb:
			return -1 if va < vb else 1
	return 0


func _check_remote_version() -> void:
	_update_http = HTTPRequest.new()
	_update_http.timeout = 6.0
	add_child(_update_http)
	_update_http.request_completed.connect(_on_version_check_completed)
	var sep := "&" if VERSION_CHECK_URL.contains("?") else "?"
	var url := "%s%st=%d" % [VERSION_CHECK_URL, sep, int(Time.get_unix_time_from_system())]
	var headers := PackedStringArray(["Cache-Control: no-cache", "User-Agent: PathogenicVietHoaMod/" + MOD_VERSION])
	var err := _update_http.request(url, headers)
	if err != OK:
		ModLoaderLog.info("Version check skipped (HTTP init err %d)." % err, LOG_NAME)


func _on_version_check_completed(result: int, response_code: int, _headers: PackedStringArray, body: PackedByteArray) -> void:
	if result != HTTPRequest.RESULT_SUCCESS or response_code != 200:
		return
	var parsed = JSON.parse_string(body.get_string_from_utf8())
	if not (parsed is Dictionary):
		return
	var latest := str(parsed.get("latest_version", ""))
	if latest.is_empty():
		return

	if _compare_semver(MOD_VERSION, latest) < 0:
		ModLoaderLog.info("New Vietnamese mod version available (%s -> %s)." % [MOD_VERSION, latest], LOG_NAME)
		_pending_remote = parsed
		_show_update_notice_overlay(latest, str(parsed.get("changelog", "")))


func _unhandled_input(event: InputEvent) -> void:
	if _update_overlay != null:
		if event.is_action_pressed("ui_cancel"):
			_dismiss_update_overlay()
		get_viewport().set_input_as_handled()


func _dismiss_update_overlay() -> void:
	if _update_overlay != null:
		_update_overlay.queue_free()
		_update_overlay = null


func _show_update_notice_overlay(latest_ver: String, changelog: String) -> void:
	if _update_overlay != null:
		return
	_update_overlay = CanvasLayer.new()
	_update_overlay.layer = 128

	var bg := ColorRect.new()
	bg.color = Color(0.02, 0.04, 0.08, 0.85)
	bg.mouse_filter = Control.MOUSE_FILTER_STOP
	bg.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_update_overlay.add_child(bg)

	var center := CenterContainer.new()
	center.mouse_filter = Control.MOUSE_FILTER_STOP
	center.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	bg.add_child(center)

	var panel := PanelContainer.new()
	panel.custom_minimum_size = Vector2(680, 0)
	var style := StyleBoxFlat.new()
	style.bg_color = Color(0.07, 0.10, 0.15, 1.0)
	style.border_color = Color(0.13, 0.77, 0.37, 1.0)
	style.set_border_width_all(2)
	style.set_corner_radius_all(14)
	style.set_content_margin_all(28)
	panel.add_theme_stylebox_override("panel", style)
	center.add_child(panel)

	var vbox := VBoxContainer.new()
	vbox.add_theme_constant_override("separation", 14)
	panel.add_child(vbox)

	var title := Label.new()
	title.text = "CÓ BẢN VIỆT HÓA MỚI (v%s)" % latest_ver
	title.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	if _exo2_font != null:
		title.add_theme_font_override("font", _exo2_font)
	title.add_theme_font_size_override("font_size", 26)
	title.add_theme_color_override("font_color", Color(0.29, 0.87, 0.50))
	vbox.add_child(title)

	var desc := Label.new()
	desc.text = "Phiên bản hiện tại: v%s   →   Phiên bản mới nhất: v%s\\n\\nBạn có thể nhấn nút bên dưới để tự động cập nhật bản mới nhất, hoặc nhấn 'Để sau' để tiếp tục chơi bình thường ở bản hiện tại." % [MOD_VERSION, latest_ver]
	desc.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	if _exo2_font != null:
		desc.add_theme_font_override("font", _exo2_font)
	desc.add_theme_font_size_override("font_size", 18)
	desc.add_theme_color_override("font_color", Color(0.92, 0.94, 0.97))
	vbox.add_child(desc)

	if not changelog.is_empty():
		var note := Label.new()
		note.text = "Có gì mới ở v%s: %s" % [latest_ver, changelog]
		note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		if _exo2_font != null:
			note.add_theme_font_override("font", _exo2_font)
		note.add_theme_font_size_override("font_size", 15)
		note.add_theme_color_override("font_color", Color(0.65, 0.75, 0.85))
		vbox.add_child(note)

	_status_label = Label.new()
	_status_label.text = ""
	_status_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_status_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	if _exo2_font != null:
		_status_label.add_theme_font_override("font", _exo2_font)
	_status_label.add_theme_font_size_override("font_size", 16)
	_status_label.add_theme_color_override("font_color", Color(0.98, 0.80, 0.15))
	vbox.add_child(_status_label)

	var hbox := HBoxContainer.new()
	hbox.alignment = BoxContainer.ALIGNMENT_CENTER
	hbox.add_theme_constant_override("separation", 14)
	vbox.add_child(hbox)

	var mod_url := str(_pending_remote.get("mod_zip_url", ""))
	var rel_url := _get_fallback_download_url()

	_update_btn = Button.new()
	_update_btn.custom_minimum_size = Vector2(330, 48)
	if _exo2_font != null:
		_update_btn.add_theme_font_override("font", _exo2_font)
	_update_btn.add_theme_font_size_override("font_size", 18)
	var btn_style := StyleBoxFlat.new()
	btn_style.bg_color = Color(0.10, 0.68, 0.36, 1.0)
	btn_style.set_corner_radius_all(8)
	btn_style.set_content_margin_all(10)
	_update_btn.add_theme_stylebox_override("normal", btn_style)
	if not mod_url.is_empty():
		_update_btn.text = "Cập nhật lên v%s & Khởi động lại" % latest_ver
		_update_btn.pressed.connect(_start_auto_download.bind(mod_url, str(_pending_remote.get("mod_zip_sha256", ""))))
	elif not rel_url.is_empty():
		_update_btn.text = "Tải bản mới v%s" % latest_ver
		_update_btn.pressed.connect(func(): OS.shell_open(rel_url))
	else:
		_update_btn.text = "Đã hiểu"
		_update_btn.pressed.connect(_dismiss_update_overlay)
	hbox.add_child(_update_btn)

	var later_btn := Button.new()
	later_btn.text = "Để sau (Chơi tiếp v%s)" % MOD_VERSION
	later_btn.custom_minimum_size = Vector2(220, 48)
	if _exo2_font != null:
		later_btn.add_theme_font_override("font", _exo2_font)
	later_btn.add_theme_font_size_override("font_size", 16)
	later_btn.pressed.connect(_dismiss_update_overlay)
	hbox.add_child(later_btn)

	get_tree().root.add_child(_update_overlay)


func _get_fallback_download_url() -> String:
	var rel_url := str(_pending_remote.get("release_page_url", ""))
	if OS.get_name() == "macOS" and not str(_pending_remote.get("macos_download_url", "")).is_empty():
		rel_url = str(_pending_remote.get("macos_download_url", ""))
	elif OS.get_name() == "Windows" and not str(_pending_remote.get("windows_download_url", "")).is_empty():
		rel_url = str(_pending_remote.get("windows_download_url", ""))
	return rel_url


func _switch_btn_to_fallback(msg: String) -> void:
	if _status_label != null:
		_status_label.text = msg
	var fallback_url := _get_fallback_download_url()
	if _update_btn != null:
		_update_btn.disabled = false
		if not fallback_url.is_empty():
			for conn in _update_btn.pressed.get_connections():
				_update_btn.pressed.disconnect(conn["callable"])
			_update_btn.text = "Mở trang tải bản mới"
			_update_btn.pressed.connect(func(): OS.shell_open(fallback_url))


func _start_auto_download(url: String, expected_sha256: String) -> void:
	if _update_btn != null:
		_update_btn.disabled = true
	if _status_label != null:
		_status_label.text = "Đang tải bản Việt Hóa mới nhất từ GitHub..."
	_download_http = HTTPRequest.new()
	_download_http.timeout = 30.0
	add_child(_download_http)
	_download_http.request_completed.connect(_on_download_completed.bind(expected_sha256))
	var sep := "&" if url.contains("?") else "?"
	var full_url := "%s%st=%d" % [url, sep, int(Time.get_unix_time_from_system())]
	var headers := PackedStringArray(["Cache-Control: no-cache", "User-Agent: PathogenicVietHoaMod/" + MOD_VERSION])
	var err := _download_http.request(full_url, headers)
	if err != OK:
		_switch_btn_to_fallback("Không thể kết nối máy chủ tải xuống (lỗi %d)." % err)


func _on_download_completed(result: int, response_code: int, _headers: PackedStringArray, body: PackedByteArray, expected_sha256: String) -> void:
	if result != HTTPRequest.RESULT_SUCCESS or response_code != 200 or body.is_empty():
		_switch_btn_to_fallback("Tải thất bại (HTTP %d). Nhấn nút để mở trang tải bản mới." % response_code)
		return

	if not expected_sha256.is_empty():
		var ctx := HashingContext.new()
		ctx.start(HashingContext.HASH_SHA256)
		ctx.update(body)
		var got_sha := ctx.finish().hex_encode().to_upper()
		if got_sha != expected_sha256.to_upper():
			_switch_btn_to_fallback("Lỗi xác thực tệp tải xuống (SHA-256 không khớp).")
			return

	var mods_dir := _ModLoaderPath.get_path_to_mods()
	var target_zip := mods_dir.path_join("{MOD_ID}.zip")
	var tmp_zip := target_zip + ".new"
	var f := FileAccess.open(tmp_zip, FileAccess.WRITE)
	if f == null:
		_switch_btn_to_fallback("Không có quyền ghi vào thư mục mods. Hãy dùng bộ cài để cập nhật.")
		return
	f.store_buffer(body)
	f.close()

	var err := DirAccess.rename_absolute(tmp_zip, target_zip)
	if err == OK:
		if _status_label != null:
			_status_label.add_theme_color_override("font_color", Color(0.29, 0.87, 0.50))
			_status_label.text = "✓ Đã cập nhật xong! Đang tự động khởi động lại game..."
		_relaunch_game_and_quit()
		return

	# On Windows the running game locks mods/bryan-vietnamese.zip -> hand off swap & relaunch to hidden PowerShell helper
	if OS.get_name() == "Windows":
		if _spawn_windows_swap_and_relaunch(tmp_zip, target_zip):
			if _status_label != null:
				_status_label.add_theme_color_override("font_color", Color(0.29, 0.87, 0.50))
				_status_label.text = "✓ Đã tải xong! Đang áp dụng bản mới và khởi động lại game..."
			get_tree().create_timer(0.25).timeout.connect(func(): get_tree().quit())
			return

	DirAccess.remove_absolute(tmp_zip)
	_switch_btn_to_fallback("Không thể ghi đè file mod khi game đang chạy. Hãy mở trang tải bộ cài mới!")


func _spawn_windows_swap_and_relaunch(tmp_zip: String, target_zip: String) -> bool:
	var user_dir := OS.get_user_data_dir()
	var ps_path := user_dir.path_join("apply_vi_update.ps1")
	var pid := OS.get_process_id()
	var exe_path := OS.get_executable_path()
	var is_steam := exe_path.to_lower().contains("steamapps")
	var esc := func(s: String) -> String: return s.replace("/", "\\\\").replace("'", "''")

	var launch_cmd := "Start-Process 'steam://rungameid/%s'" % STEAM_APP_ID if is_steam else "Start-Process -FilePath '%s' -WorkingDirectory '%s'" % [esc.call(exe_path), esc.call(exe_path.get_base_dir())]
	var ps_lines := PackedStringArray([
		"$ErrorActionPreference = 'SilentlyContinue'",
		"Wait-Process -Id %d -Timeout 20" % pid,
		"Start-Sleep -Milliseconds 350",
		"$tmp = '%s'" % esc.call(tmp_zip),
		"$dst = '%s'" % esc.call(target_zip),
		"for ($i = 0; $i -lt 20; $i++) {{",
		"  try {{ Move-Item -LiteralPath $tmp -Destination $dst -Force -ErrorAction Stop; break }}",
		"  catch {{ Start-Sleep -Milliseconds 300 }}",
		"}}",
		"$ud = '%s'" % esc.call(user_dir),
		"Remove-Item -LiteralPath (Join-Path $ud 'mods_recovery.json') -Force",
		"Remove-Item -LiteralPath (Join-Path $ud 'boot_in_progress') -Force",
		launch_cmd,
		"Remove-Item -LiteralPath $PSCommandPath -Force",
	])
	var ps_code := "\\n".join(ps_lines) + "\\n"

	var pf := FileAccess.open(ps_path, FileAccess.WRITE)
	if pf == null:
		return false
	pf.store_string(ps_code)
	pf.close()
	var created_pid := OS.create_process("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", ps_path.replace("/", "\\\\")])
	return created_pid > 0


func _relaunch_game_and_quit() -> void:
	var exe_path := OS.get_executable_path()
	if exe_path.to_lower().contains("steamapps"):
		OS.shell_open("steam://rungameid/" + STEAM_APP_ID)
	else:
		OS.create_process(exe_path, [])
	get_tree().create_timer(0.3).timeout.connect(func(): get_tree().quit())
'''


OPTIONS_MENU_EXT_GD = '''extends "res://scn/ui/options_menu.gd"


func _ready() -> void:
	if not languages.has("vi"):
		languages.append("vi")
	var lang_btn := get_node_or_null("%LanguageButton") as OptionButton
	if lang_btn != null and lang_btn.item_count < languages.size():
		lang_btn.add_item("Ngôn ngữ: Tiếng Việt")
	super._ready()
	_localize_fps_items()
	var signal_bus := get_node_or_null("/root/SignalBus")
	if signal_bus != null and signal_bus.has_signal("language_changed"):
		if not signal_bus.language_changed.is_connected(_localize_fps_items):
			signal_bus.language_changed.connect(_localize_fps_items)


func _localize_fps_items() -> void:
	var fps_btn := get_node_or_null("%FPSButton") as OptionButton
	if fps_btn == null:
		return
	var is_vi := TranslationServer.get_locale().begins_with("vi")
	for i in range(fps_btn.item_count):
		var id := fps_btn.get_item_id(i)
		if id >= 30:
			fps_btn.set_item_text(i, ("FPS: Tối đa %d" if is_vi else "FPS: Max %d") % id)
'''


def main():
    with open(os.path.join(MOD_SRC_DIR, "update_config.json"), "r", encoding="utf-8") as f:
        cfg = json.load(f)
    with open(os.path.join(MOD_SRC_DIR, "patches_vi.json"), "r", encoding="utf-8") as f:
        patches = json.load(f)

    version = cfg["version"]
    version_check_url = cfg.get("version_check_url", "")

    existing_zip = os.path.join(RELEASE_DIR, f"{MOD_ID}.zip")
    if not os.path.exists(existing_zip):
        raise FileNotFoundError(f"Base mod zip not found: {existing_zip}")

    with zipfile.ZipFile(existing_zip, "r") as zf:
        orig_main_rsrc = zf.read(f"mods-unpacked/{MOD_ID}/translations/translations.vi.translation")
        orig_menus_rsrc = zf.read(f"mods-unpacked/{MOD_ID}/translations/menus_translations.vi.translation")

    new_main_rsrc = patch_translation_rsrc(orig_main_rsrc, patches.get("main", {}), "OptimizedTranslation_vi001")
    new_menus_rsrc = patch_translation_rsrc(orig_menus_rsrc, patches.get("menus", {}), "OptimizedTranslation_vi002")

    manifest = {
        "dependencies": [],
        "description": "Vietnamese (Tiếng Việt) contextual localization for Pathogenic — Copyright © Trần Thanh Duy.",
        "extra": {
            "godot": {
                "authors": ["Trần Thanh Duy"],
                "compatible_game_version": [],
                "compatible_mod_loader_version": ["7.0.0"],
                "config_schema": {},
                "description_rich": "",
                "image": None,
                "incompatibilities": [],
                "load_before": [],
                "optional_dependencies": [],
                "tags": ["GUI"],
            }
        },
        "name": MOD_NAME,
        "namespace": MOD_NAMESPACE,
        "version_number": version,
        "website_url": cfg.get("release_page_url", ""),
    }

    mod_main_gd = render_mod_main_gd(version, version_check_url)

    prefix = f"mods-unpacked/{MOD_ID}"
    tmp_zip = existing_zip + ".tmp"
    with zipfile.ZipFile(tmp_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        zf.writestr(f"{prefix}/manifest.json", json.dumps(manifest, ensure_ascii=False, indent="\t"))
        zf.writestr(f"{prefix}/mod_main.gd", mod_main_gd)
        zf.writestr(f"{prefix}/extensions/scn/ui/options_menu.gd", OPTIONS_MENU_EXT_GD)
        zf.writestr(f"{prefix}/translations/translations.vi.translation", new_main_rsrc)
        zf.writestr(f"{prefix}/translations/menus_translations.vi.translation", new_menus_rsrc)
    os.replace(tmp_zip, existing_zip)

    mod_sha = hashlib.sha256(open(existing_zip, "rb").read()).hexdigest().upper()
    print(f"Built mod v{version}: {existing_zip} ({os.path.getsize(existing_zip):,} bytes, SHA256={mod_sha})")

    # Write Pathogenic/version.json for remote mandatory update hosting (GitLab / GitHub raw)
    def fmt_url(val: str) -> str:
        return (val or "").replace("{version}", version)

    version_manifest = {
        "game": "Pathogenic",
        "mod_id": MOD_ID,
        "latest_version": version,
        "min_required_version": cfg.get("min_required_version", version),
        "force_update": bool(cfg.get("force_update", True)),
        "changelog": cfg.get("changelog", ""),
        "mod_zip_url": fmt_url(cfg.get("mod_zip_url", "")),
        "mod_zip_sha256": mod_sha,
        "windows_download_url": fmt_url(cfg.get("windows_download_url", "")),
        "macos_download_url": fmt_url(cfg.get("macos_download_url", "")),
        "release_page_url": fmt_url(cfg.get("release_page_url", "")),
    }
    ver_json_path = os.path.join(GAME_DIR, "version.json")
    with open(ver_json_path, "w", encoding="utf-8") as wf:
        json.dump(version_manifest, wf, ensure_ascii=False, indent=2)
    print(f"Updated version manifest: {ver_json_path}")


if __name__ == "__main__":
    main()

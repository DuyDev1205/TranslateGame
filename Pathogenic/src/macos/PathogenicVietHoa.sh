#!/bin/zsh
set -u

MOD_ID="bryan-vietnamese"
MOD_FILENAME="bryan-vietnamese.zip"
STEAM_APP_ID="3808690"

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
RESOURCES_DIR="$(cd "$SCRIPT_DIR/../Resources" && pwd)"
MOD_SRC="$RESOURCES_DIR/$MOD_FILENAME"
ICON_PATH="$RESOURCES_DIR/AppIcon.icns"

# Primary mode: Launch modern native macOS dark WKWebView UI (matches Windows launcher)
if [[ -f "$RESOURCES_DIR/ui_mac.jxa" && -f "$RESOURCES_DIR/ui.html" ]]; then
	/usr/bin/osascript -l JavaScript "$RESOURCES_DIR/ui_mac.jxa" "$RESOURCES_DIR" >/dev/null 2>&1 && exit 0
fi
# Automatic fallback below: native AppleScript dialog if WebKit/JXA fails on an older system

# --- Helper: find Pathogenic.app (case-insensitive) inside a folder ---
find_app_bundle() {
	local dir="$1"
	[[ -d "$dir" ]] || return 1
	if [[ -d "$dir/Pathogenic.app" ]]; then
		echo "$dir/Pathogenic.app"
		return 0
	fi
	if [[ -d "$dir/pathogenic.app" ]]; then
		echo "$dir/pathogenic.app"
		return 0
	fi
	return 1
}

is_valid_game_dir() {
	local dir="$1"
	[[ -n "$dir" && -d "$dir" ]] || return 1
	if find_app_bundle "$dir" >/dev/null 2>&1; then
		return 0
	fi
	if [[ -f "$dir/pathogenic.pck" || -f "$dir/Pathogenic.pck" ]]; then
		return 0
	fi
	return 1
}

normalize_game_dir() {
	local p="$1"
	p="${p%/}"
	[[ -z "$p" ]] && return 0

	# If user selected Pathogenic.app directly, step up to the folder containing it
	if [[ "$p" == *.app && -d "$p" ]]; then
		local parent="$(dirname "$p")"
		if is_valid_game_dir "$parent"; then
			echo "$parent"
			return 0
		fi
	fi

	# If user selected a file inside the bundle or game folder
	if [[ -f "$p" ]]; then
		p="$(dirname "$p")"
	fi

	if is_valid_game_dir "$p"; then
		echo "$p"
		return 0
	fi

	# If user selected the 'mods' subfolder inside Pathogenic
	local parent="$(dirname "$p")"
	if is_valid_game_dir "$parent"; then
		echo "$parent"
		return 0
	fi

	echo "$p"
}

auto_detect_game() {
	local -a candidates
	local steam_base="$HOME/Library/Application Support/Steam"
	candidates=(
		"$steam_base/steamapps/common/Pathogenic"
		"/Applications/Pathogenic"
		"$HOME/Applications/Pathogenic"
		"/Applications"
		"$HOME/Applications"
	)

	# Parse Steam libraryfolders.vdf for secondary / external drives
	local vdf="$steam_base/steamapps/libraryfolders.vdf"
	if [[ -f "$vdf" ]]; then
		local lib
		while IFS= read -r lib; do
			[[ -n "$lib" ]] && candidates+=("$lib/steamapps/common/Pathogenic")
		done < <(awk -F'"' '/"path"/{print $4}' "$vdf" 2>/dev/null)
	fi

	local c
	for c in "${candidates[@]}"; do
		if is_valid_game_dir "$c"; then
			echo "$c"
			return 0
		fi
	done
	return 1
}

is_mod_installed() {
	local dir="$1"
	[[ -f "$dir/mods/$MOD_FILENAME" ]]
}

is_game_running() {
	pgrep -ix "Pathogenic" >/dev/null 2>&1
}

# Safely enable mod in Godot ModLoader profile using macOS built-in JXA (no Python/jq needed)
ensure_mod_enabled_in_profile() {
	local dest_zip="$1"
	local profile_file="$HOME/Library/Application Support/Godot/app_userdata/Pathogenic/mod_user_profiles.json"
	[[ -f "$profile_file" ]] || return 0

	/usr/bin/osascript -l JavaScript - "$profile_file" "$MOD_ID" "$dest_zip" >/dev/null 2>&1 <<'JXA'
ObjC.import('Foundation');
function run(argv) {
	var profilePath = argv[0];
	var modId = argv[1];
	var zipPath = argv[2];
	var nsStr = $.NSString.stringWithContentsOfFileEncodingError(profilePath, $.NSUTF8StringEncoding, null);
	if (!nsStr || nsStr.isNil()) return;
	var data = JSON.parse(ObjC.unwrap(nsStr));
	if (!data || typeof data !== 'object') return;
	var cur = data.current_profile || 'default';
	if (!data.profiles || !data.profiles[cur]) return;
	if (!data.profiles[cur].mod_list) data.profiles[cur].mod_list = {};
	data.profiles[cur].mod_list[modId] = { is_active: true, zip_path: zipPath };
	var out = JSON.stringify(data, null, '\t');
	$(out).writeToFileAtomicallyEncodingError(profilePath, true, $.NSUTF8StringEncoding, null);
}
JXA
}

# --- Native macOS Dialog Wrappers (zero injection via argv) ---
show_info() {
	local title="$1"
	local msg="$2"
	/usr/bin/osascript - "$title" "$msg" "$ICON_PATH" <<'APPLESCRIPT'
on run argv
	set dlgTitle to item 1 of argv
	set dlgMsg to item 2 of argv
	set iconPosix to item 3 of argv
	try
		display dialog dlgMsg with title dlgTitle buttons {"OK"} default button "OK" with icon (POSIX file iconPosix as alias)
	on error
		display dialog dlgMsg with title dlgTitle buttons {"OK"} default button "OK"
	end try
end run
APPLESCRIPT
}

show_error() {
	local title="$1"
	local msg="$2"
	/usr/bin/osascript - "$title" "$msg" <<'APPLESCRIPT'
on run argv
	display alert (item 1 of argv) message (item 2 of argv) as critical buttons {"OK"} default button "OK"
end run
APPLESCRIPT
}

ask_yes_no() {
	local title="$1"
	local msg="$2"
	local yes_btn="$3"
	local no_btn="$4"
	local res
	res=$(/usr/bin/osascript - "$title" "$msg" "$yes_btn" "$no_btn" "$ICON_PATH" <<'APPLESCRIPT'
on run argv
	set dlgTitle to item 1 of argv
	set dlgMsg to item 2 of argv
	set yesBtn to item 3 of argv
	set noBtn to item 4 of argv
	set iconPosix to item 5 of argv
	try
		set r to display dialog dlgMsg with title dlgTitle buttons {noBtn, yesBtn} default button yesBtn cancel button noBtn with icon (POSIX file iconPosix as alias)
		return button returned of r
	on error number -128
		return noBtn
	end try
end run
APPLESCRIPT
)
	[[ "$res" == "$yes_btn" ]]
}

choose_game_folder() {
	local start_dir="$1"
	local default_loc="$HOME/Library/Application Support/Steam/steamapps/common"
	if [[ -n "$start_dir" && -d "$start_dir" ]]; then
		default_loc="$start_dir"
	elif [[ ! -d "$default_loc" ]]; then
		default_loc="$HOME"
	fi

	/usr/bin/osascript - "$default_loc" <<'APPLESCRIPT'
on run argv
	set startPosix to item 1 of argv
	try
		set picked to choose folder with prompt "Chọn thư mục cài game Pathogenic (thư mục chứa Pathogenic.app):" default location (POSIX file startPosix as alias)
		return POSIX path of picked
	on error number -128
		return ""
	end try
end run
APPLESCRIPT
}

launch_game() {
	local dir="$1"
	if [[ "$dir" == *"steamapps"* ]]; then
		open "steam://rungameid/$STEAM_APP_ID" >/dev/null 2>&1 &
	else
		local app_bundle
		app_bundle="$(find_app_bundle "$dir" 2>/dev/null || true)"
		if [[ -n "$app_bundle" ]]; then
			open "$app_bundle" >/dev/null 2>&1 &
		fi
	fi
}

do_install() {
	local dir="$1"
	if [[ ! -f "$MOD_SRC" ]]; then
		show_error "Lỗi gói cài đặt" "Không tìm thấy file $MOD_FILENAME tích hợp bên trong ứng dụng."
		return 1
	fi

	if is_game_running; then
		if ! ask_yes_no "Cảnh báo" $'Game Pathogenic đang chạy!\nBạn nên đóng game trước khi cài để tránh lỗi.\n\nVẫn tiếp tục cài đặt?' "Vẫn cài" "Hủy"; then
			return 1
		fi
	fi

	local mods_dir="$dir/mods"
	if ! mkdir -p "$mods_dir" 2>/dev/null; then
		show_error "Không có quyền ghi" "Không thể tạo thư mục:
$mods_dir

Hãy kiểm tra quyền ghi của thư mục game."
		return 1
	fi

	local dest_zip="$mods_dir/$MOD_FILENAME"
	if ! cp -f "$MOD_SRC" "$dest_zip" 2>/dev/null; then
		show_error "Cài đặt thất bại" "Không thể chép file mod tới:
$dest_zip"
		return 1
	fi

	ensure_mod_enabled_in_profile "$dest_zip"

	local ok_msg="Cài đặt Việt Hóa thành công!

File mod đã được lưu tại:
$dest_zip

Bước tiếp theo:
1. Mở game Pathogenic.
2. Vào Settings → Game → Language.
3. Chọn \"Ngôn ngữ: Tiếng Việt\" ở cuối danh sách."

	if ask_yes_no "Pathogenic — Hoàn tất!" "$ok_msg" "Mở game ngay" "Đóng"; then
		launch_game "$dir"
	fi
	return 0
}

do_uninstall() {
	local dir="$1"
	if is_game_running; then
		show_error "Game đang chạy" "Vui lòng đóng game Pathogenic trước khi gỡ bản Việt Hóa."
		return 1
	fi

	if ! ask_yes_no "Xác nhận gỡ Việt Hóa" $'Bạn có chắc muốn gỡ bản Việt Hóa khỏi thư mục game?\n(File gốc game không bị ảnh hưởng)' "Gỡ Việt Hóa" "Hủy"; then
		return 1
	fi

	local dest_zip="$dir/mods/$MOD_FILENAME"
	if [[ -f "$dest_zip" ]]; then
		rm -f "$dest_zip" 2>/dev/null || {
			show_error "Gỡ thất bại" "Không thể xóa file:
$dest_zip"
			return 1
		}
	fi
	show_info "Hoàn tất" $'Đã gỡ bỏ bản Việt Hóa thành công!\nGame Pathogenic đã trở về nguyên bản.'
	return 0
}

show_guide() {
	local guide_msg="HƯỚNG DẪN SỬ DỤNG VIỆT HÓA PATHOGENIC (macOS)

1. Đóng game Pathogenic (nếu đang mở).
2. Chọn thư mục chứa Pathogenic.app (mặc định trên Steam:
   ~/Library/Application Support/Steam/steamapps/common/Pathogenic).
3. Nhấn \"Cài đặt Việt Hóa\" — mod sẽ được lưu tại mods/bryan-vietnamese.zip.
4. Mở game → Settings → Game → Language → chọn \"Ngôn ngữ: Tiếng Việt\".

• An toàn tuyệt đối: Không chỉnh sửa gói Pathogenic.app gốc, không mất thành tựu Steam, vẫn giữ nguyên khi game cập nhật.
• Muốn tắt tạm thời: Vào mục Mods ở menu chính và tắt mod \"vietnamese\"."
	show_info "Pathogenic — Hướng dẫn chi tiết" "$guide_msg"
}

# --- Main Loop ---
GAME_DIR="$(auto_detect_game 2>/dev/null || true)"

while true; do
	if is_valid_game_dir "$GAME_DIR"; then
		if is_mod_installed "$GAME_DIR"; then
			STATUS_LINE="Trạng thái: ✓ Đã cài đặt Việt Hóa"
			MSG="PATHOGENIC — BỘ CÀI VIỆT HÓA (v1.0.0)
Bản dịch Tiếng Việt theo ngữ cảnh (1.865 chuỗi + chuẩn font tiêu đề)

Thư mục game:
$GAME_DIR

$STATUS_LINE

Sau khi cài, mở game → Settings → Game → Language → chọn \"Ngôn ngữ: Tiếng Việt\"."

			CHOICE=$(/usr/bin/osascript - "$MSG" "$ICON_PATH" <<'APPLESCRIPT'
on run argv
	set dlgMsg to item 1 of argv
	set iconPosix to item 2 of argv
	try
		set r to display dialog dlgMsg with title "Pathogenic — Bộ Cài Việt Hóa (macOS)" buttons {"Thoát", "Tùy chọn khác...", "Cập nhật Việt Hóa"} default button "Cập nhật Việt Hóa" cancel button "Thoát" with icon (POSIX file iconPosix as alias)
		return button returned of r
	on error number -128
		return "Thoát"
	end try
end run
APPLESCRIPT
)
			case "$CHOICE" in
				"Cập nhật Việt Hóa")
					do_install "$GAME_DIR"
					;;
				"Tùy chọn khác...")
					SUB=$(/usr/bin/osascript <<'APPLESCRIPT'
set opts to {"Mở game Pathogenic", "Chọn thư mục game khác...", "Mở thư mục mods trong Finder", "Gỡ Việt Hóa", "Xem hướng dẫn chi tiết"}
set picked to choose from list opts with title "Pathogenic — Tùy chọn khác" with prompt "Chọn thao tác bạn muốn thực hiện:" OK button name "Chọn" cancel button name "Quay lại"
if picked is false then return ""
return item 1 of picked
APPLESCRIPT
)
					case "$SUB" in
						"Mở game Pathogenic")
							launch_game "$GAME_DIR"
							exit 0
							;;
						"Chọn thư mục game khác...")
							PICKED="$(choose_game_folder "$GAME_DIR")"
							if [[ -n "$PICKED" ]]; then
								GAME_DIR="$(normalize_game_dir "$PICKED")"
							fi
							;;
						"Mở thư mục mods trong Finder")
							mkdir -p "$GAME_DIR/mods"
							open "$GAME_DIR/mods"
							;;
						"Gỡ Việt Hóa")
							do_uninstall "$GAME_DIR"
							;;
						"Xem hướng dẫn chi tiết")
							show_guide
							;;
					esac
					;;
				*)
					exit 0
					;;
			esac
		else
			STATUS_LINE="Trạng thái: ● Sẵn sàng cài đặt"
			MSG="PATHOGENIC — BỘ CÀI VIỆT HÓA (v1.0.0)
Bản dịch Tiếng Việt theo ngữ cảnh (1.865 chuỗi + chuẩn font tiêu đề)

Thư mục game:
$GAME_DIR

$STATUS_LINE

Nhấn \"Cài đặt Việt Hóa\" để tự động chép mod vào thư mục mods/ của game (không sửa file gốc)."

			CHOICE=$(/usr/bin/osascript - "$MSG" "$ICON_PATH" <<'APPLESCRIPT'
on run argv
	set dlgMsg to item 1 of argv
	set iconPosix to item 2 of argv
	try
		set r to display dialog dlgMsg with title "Pathogenic — Bộ Cài Việt Hóa (macOS)" buttons {"Thoát", "Chọn thư mục...", "Cài đặt Việt Hóa"} default button "Cài đặt Việt Hóa" cancel button "Thoát" with icon (POSIX file iconPosix as alias)
		return button returned of r
	on error number -128
		return "Thoát"
	end try
end run
APPLESCRIPT
)
			case "$CHOICE" in
				"Cài đặt Việt Hóa")
					do_install "$GAME_DIR"
					;;
				"Chọn thư mục...")
					PICKED="$(choose_game_folder "$GAME_DIR")"
					if [[ -n "$PICKED" ]]; then
						GAME_DIR="$(normalize_game_dir "$PICKED")"
					fi
					;;
				*)
					exit 0
					;;
			esac
		fi
	else
		EXTRA_NOTE=""
		if [[ -n "$GAME_DIR" ]]; then
			EXTRA_NOTE="Thư mục vừa chọn không chứa Pathogenic.app:
$GAME_DIR

"
		fi
		MSG="PATHOGENIC — BỘ CÀI VIỆT HÓA (v1.0.0)
Bản dịch Tiếng Việt theo ngữ cảnh (1.865 chuỗi + chuẩn font tiêu đề)

${EXTRA_NOTE}Chưa tự động tìm thấy thư mục cài game Pathogenic trên máy Mac này.

Mẹo tìm nhanh trên Steam:
Mở Steam → chuột phải vào Pathogenic → Manage → Browse local files.
Sau đó nhấn \"Chọn thư mục...\" và trỏ đến thư mục đó."

		CHOICE=$(/usr/bin/osascript - "$MSG" "$ICON_PATH" <<'APPLESCRIPT'
on run argv
	set dlgMsg to item 1 of argv
	set iconPosix to item 2 of argv
	try
		set r to display dialog dlgMsg with title "Pathogenic — Bộ Cài Việt Hóa (macOS)" buttons {"Thoát", "Xem hướng dẫn", "Chọn thư mục..."} default button "Chọn thư mục..." cancel button "Thoát" with icon (POSIX file iconPosix as alias)
		return button returned of r
	on error number -128
		return "Thoát"
	end try
end run
APPLESCRIPT
)
		case "$CHOICE" in
			"Chọn thư mục...")
				PICKED="$(choose_game_folder "$GAME_DIR")"
				if [[ -n "$PICKED" ]]; then
					GAME_DIR="$(normalize_game_dir "$PICKED")"
				fi
				;;
			"Xem hướng dẫn")
				show_guide
				;;
			*)
				exit 0
				;;
		esac
	fi
done

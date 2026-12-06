# TranslateGame — Kho Việt Hóa Game

Copyright © Trần Thanh Duy

Mỗi game được tổ chức trong một thư mục riêng theo cấu trúc thống nhất:

```text
TranslateGame/
└── <TenGame>/
    ├── version.json  # Manifest phiên bản dùng cho kiểm tra bắt buộc cập nhật từ xa
    ├── release/      # Thành phẩm sẵn sàng chia sẻ (Windows + macOS + mod rời + hướng dẫn)
    └── src/          # Mã nguồn mod, bộ cài Windows & macOS, script build và tài nguyên đồ họa
```

## Danh sách game

### 1. Pathogenic (`Pathogenic/`)
- **Tải bản phát hành mới nhất (GitHub Releases)**: https://github.com/DuyDev1205/TranslateGame/releases/latest
- **Phiên bản Việt hóa**: `v1.2.3` (1.865 chuỗi dịch theo ngữ cảnh, giữ nguyên thuật ngữ quen thuộc như Multiplayer/Codex/Seed/Artbook/Plasmid, sửa chuẩn font tiêu đề + spacing + chữ tên cơ quan tiếng Việt; bộ cài luôn ép cài bản mới nhất từ GitHub khi bấm cài, còn nếu tắt vẫn chơi bản cũ bình thường).
- **Windows**: `Pathogenic/release/Pathogenic_VietHoa_Windows_v1.2.3.zip` (hoặc gửi lẻ `Pathogenic/release/Pathogenic_VietHoa_Installer.exe`).
- **macOS (M1–M4 & Intel)**: `Pathogenic/release/Pathogenic_VietHoa_macOS_v1.2.3.zip` — giải nén ra là có ngay **`Pathogenic VietHoa Installer.app`** giao diện tối đồng bộ 100% với bản Windows. (Nếu muốn đóng thêm file `.dmg` chuẩn Apple trên máy Mac, chạy `zsh Pathogenic/src/macos/make_dmg_on_mac.sh`).
- **Build lại cả mod + Windows + macOS (1 lệnh trên Windows)**:
  ```powershell
  powershell -ExecutionPolicy Bypass -File Pathogenic\src\build_all.ps1
  ```
- **Phát hành bản dịch mới & ép người dùng cũ tự cập nhật**:
  1. Sửa bản dịch trong `Pathogenic/src/mod/patches_vi.json`, sau đó tăng `version` và `min_required_version` trong `Pathogenic/src/mod/update_config.json`.
  2. Chạy `powershell -ExecutionPolicy Bypass -File Pathogenic\src\build_all.ps1`.
  3. Commit + push lên nhánh `main` (để cập nhật `Pathogenic/version.json` và `Pathogenic/release/bryan-vietnamese.zip`), rồi tạo GitHub Release mới (tag `pathogenic-v<version>`) đính kèm các file trong `Pathogenic/release/`. Toàn bộ người chơi đang dùng bản cũ sẽ tự động nhận thông báo bắt buộc cập nhật ngay khi mở game hoặc mở bộ cài.

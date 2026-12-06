$ErrorActionPreference = 'Stop'
$srcDir = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "=== [1/3] Build bản mod Việt Hóa (bryan-vietnamese.zip + version.json) ==="
python (Join-Path $srcDir 'mod\build_mod.py')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host ""
Write-Host "=== [2/3] Build bản cài đặt Windows ==="
& (Join-Path $srcDir 'windows\build_windows.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host ""
Write-Host "=== [3/3] Build bản cài đặt macOS ==="
python (Join-Path $srcDir 'macos\build_macos.py')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host ""
Write-Host "Hoàn tất build Mod + Windows + macOS!"

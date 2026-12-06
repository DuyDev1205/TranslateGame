$ErrorActionPreference = 'Stop'
$winDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Split-Path -Parent $winDir
$gameDir = Split-Path -Parent $srcDir
$assetsDir = Join-Path $srcDir 'assets'
$modCfgPath = Join-Path $srcDir 'mod\update_config.json'
$releaseDir = Join-Path $gameDir 'release'
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$cfg = Get-Content -Raw -Encoding UTF8 $modCfgPath | ConvertFrom-Json
$ver = $cfg.version

$fxDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpfDir = Join-Path $fxDir 'WPF'
$csc = Join-Path $fxDir 'csc.exe'
if (-not (Test-Path $csc)) {
    throw "Không tìm thấy C# compiler tại $csc"
}

$modZip = Join-Path $releaseDir 'bryan-vietnamese.zip'
if (-not (Test-Path $modZip)) {
    throw "Không tìm thấy file mod tại $modZip"
}

$logoPng = Join-Path $assetsDir 'logo_banner.png'
$cardPng = Join-Path $assetsDir 'icon_card.png'
$icoPath = Join-Path $assetsDir 'app.ico'
$outExe = Join-Path $releaseDir 'Pathogenic_VietHoa_Installer.exe'
$srcCs = Join-Path $winDir 'PathogenicVietHoaInstaller.cs'

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/codepage:65001',
    '/utf8output',
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.IO.Compression.dll',
    '/r:System.Web.Extensions.dll',
    "/r:$fxDir\System.Xaml.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll",
    "/resource:$modZip,bryan-vietnamese.zip",
    "/resource:$modCfgPath,update_config.json",
    "/resource:$logoPng,logo_banner.png",
    "/resource:$cardPng,icon_card.png",
    "/out:$outExe"
)
if (Test-Path $icoPath) {
    $cscArgs += "/win32icon:$icoPath"
}
$cscArgs += $srcCs

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Biên dịch Windows installer thất bại (exit code $LASTEXITCODE)"
}

# Remove older versioned zip files cleanly
Get-ChildItem -Path $releaseDir -Filter 'Pathogenic_VietHoa_Windows_v*.zip' | Remove-Item -Force -ErrorAction SilentlyContinue
$guideTxt = Join-Path $releaseDir 'HUONG_DAN_CAI_DAT.txt'
$releaseZip = Join-Path $releaseDir "Pathogenic_VietHoa_Windows_v$ver.zip"

Add-Type -AssemblyName System.IO.Compression
$zipFs = [System.IO.File]::Create($releaseZip)
try {
    $zip = New-Object System.IO.Compression.ZipArchive($zipFs, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($fp in @($outExe, $guideTxt, $modZip)) {
            $entry = $zip.CreateEntry([System.IO.Path]::GetFileName($fp), [System.IO.Compression.CompressionLevel]::Optimal)
            $inFs = $null
            for ($attempt = 0; $attempt -lt 10; $attempt++) {
                try {
                    $inFs = [System.IO.File]::Open($fp, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                    break
                } catch {
                    Start-Sleep -Milliseconds 300
                }
            }
            if ($null -eq $inFs) { throw "Không đọc được file để nén: $fp" }
            try {
                $es = $entry.Open()
                try { $inFs.CopyTo($es) } finally { $es.Dispose() }
            } finally {
                $inFs.Dispose()
            }
        }
    } finally {
        $zip.Dispose()
    }
} finally {
    $zipFs.Dispose()
}

Write-Host "Build Windows v$ver thành công:"
Write-Host "  - $outExe ($((Get-Item $outExe).Length) bytes)"
Write-Host "  - $releaseZip ($((Get-Item $releaseZip).Length) bytes)"

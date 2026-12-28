param(
    [string]$ReleaseUrl = "",
    [switch]$TestLocalWinget
)

$ErrorActionPreference = "Stop"

Write-Host "[1/3] Publishing lean framework-dependent single-file .exe..." -ForegroundColor Cyan
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) {
    Write-Error "Inno Setup 6 is required to compile the WinGet installer. Install via: winget install JRSoftware.InnoSetup"
}

Write-Host "[2/3] Compiling Inno Setup installer (KhmerDateTime-Setup.exe)..." -ForegroundColor Cyan
& $iscc installer.iss

$setupExe = Resolve-Path ".\dist-installer\KhmerDateTime-Setup.exe"
$sha256 = (Get-FileHash -Path $setupExe -Algorithm SHA256).Hash
$sizeKb = [Math]::Round((Get-Item $setupExe).Length / 1KB, 1)
Write-Host "Built: $setupExe ($sizeKb KB)" -ForegroundColor Green
Write-Host "SHA256: $sha256" -ForegroundColor Yellow

Write-Host "[3/3] Updating WinGet installer manifest SHA256..." -ForegroundColor Cyan
$manifestPath = ".\winget\KhmerUtility.KhmerDateTimeTray.installer.yaml"
$content = Get-Content $manifestPath -Raw
$content = $content -replace "InstallerSha256: [0-9A-Fa-f]{64}", "InstallerSha256: $sha256"
if ($ReleaseUrl -ne "") {
    $content = $content -replace "InstallerUrl: .*", "InstallerUrl: $ReleaseUrl"
}
Set-Content -Path $manifestPath -Value $content -NoNewline -Encoding UTF8

Write-Host "Validating WinGet manifest..." -ForegroundColor Cyan
winget validate --manifest .\winget

if ($TestLocalWinget) {
    Write-Host "Running local WinGet install test..." -ForegroundColor Cyan
    winget settings --enable LocalManifestFiles
    winget install --manifest .\winget
}

# ============================================================================
# Build-Release.ps1 — Build DcsAtcWarbirds.dll & Package GitHub Release ZIP
# ============================================================================
param(
    [string]$Version = "v1.1.0",
    [string[]]$ExtraPrivacyTerms = @()
)
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
Write-Host "=== DCS-ATC Warbirds Mod Release Builder ($Version) ===" -ForegroundColor Cyan

# 1. Privacy & secret scan
Write-Host "`n[1/4] Running privacy scan..." -ForegroundColor Yellow
& "$Root\Check-Privacy.ps1" -ExtraTerms $ExtraPrivacyTerms
if ($LASTEXITCODE -ne 0) { throw "Privacy check failed." }

# 2. Locate .NET 8 SDK and build DcsAtcWarbirds.dll (Release)
Write-Host "`n[2/4] Building DcsAtcWarbirds.csproj (Release)..." -ForegroundColor Yellow
$candidates = @()
$pathDotnet = (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
if ($pathDotnet) { $candidates += $pathDotnet }
if (Test-Path "$env:LOCALAPPDATA\dotnet-sdk8\dotnet.exe") { $candidates += "$env:LOCALAPPDATA\dotnet-sdk8\dotnet.exe" }

$dotnet = $null
foreach ($cand in $candidates) {
    $sdks = & $cand --list-sdks 2>$null
    if ($sdks -match '^8\.') { $dotnet = $cand; break }
}
if (-not $dotnet) {
    throw "Could not find a .NET 8 SDK. Install .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0) and retry."
}
Write-Host "Using .NET 8 SDK: $dotnet" -ForegroundColor DarkGray

& $dotnet build "$Root\DcsAtcWarbirds.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }

$builtDll = "$Root\bin\Release\net8.0\DcsAtcWarbirds.dll"
if (-not (Test-Path $builtDll)) { throw "Built DLL not found at $builtDll" }
Copy-Item $builtDll "$Root\DcsAtcWarbirds.dll" -Force
Write-Host "Updated root DcsAtcWarbirds.dll ($([Math]::Round((Get-Item "$Root\DcsAtcWarbirds.dll").Length / 1KB, 1)) KB)" -ForegroundColor Green

# 3. Verify all required release artifacts exist
Write-Host "`n[3/4] Verifying release files..." -ForegroundColor Yellow
$requiredFiles = @(
    'Install.bat',
    'Uninstall.bat',
    'Install-WarbirdsMod.ps1',
    'DcsAtcWarbirds.dll',
    'DcsAtcWarbirds.lua',
    'DcsAtcWarbirdsWing.lua',
    'FfmpegWarbirds.exe',
    'warbirds.ico',
    'charts-warbirds.jsonc',
    'Warbirds_Pilot_Manual_1944.html',
    'Warbirds_Pilot_Manual_1944.pdf',
    'README.md',
    'CREDITS.md',
    'LICENSE'
)
$requiredDirs = @(
    'warbirds-kneeboard',
    'manual-art'
)
foreach ($rf in $requiredFiles) {
    if (-not (Test-Path (Join-Path $Root $rf))) { throw "Missing required file: $rf" }
}
foreach ($rd in $requiredDirs) {
    if (-not (Test-Path (Join-Path $Root $rd))) { throw "Missing required folder: $rd" }
}

# 4. Stage & zip clean distribution
Write-Host "`n[4/4] Packaging release ZIP..." -ForegroundColor Yellow
$releaseDir = Join-Path $Root "release"
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

$pkgName  = "DCS-ATC-Warbirds-$Version"
$stageDir = Join-Path $releaseDir $pkgName
$zipPath  = Join-Path $releaseDir "$pkgName.zip"

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
if (Test-Path $zipPath)  { Remove-Item $zipPath -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

foreach ($rf in $requiredFiles) {
    Copy-Item (Join-Path $Root $rf) (Join-Path $stageDir $rf) -Force
}
foreach ($rd in $requiredDirs) {
    Copy-Item (Join-Path $Root $rd) (Join-Path $stageDir $rd) -Recurse -Force
}

Compress-Archive -Path "$stageDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item $stageDir -Recurse -Force

$zipKb = [Math]::Round((Get-Item $zipPath).Length / 1KB, 1)
Write-Host "`n=== Release Ready: $zipPath ($zipKb KB) ===" -ForegroundColor Green

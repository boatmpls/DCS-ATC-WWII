# ============================================================================
# Install-WarbirdsMod.ps1 — One-Click Installer & Updater for DCS-ATC Warbirds
# ============================================================================
# Run normally to install/re-apply (e.g. after a DCS-ATC update).
# Run with -Uninstall to revert everything to 100% stock DCS-ATC.
# ============================================================================
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'

$Workspace = Split-Path -Parent $MyInvocation.MyCommand.Path
$AtcDir    = "$env:LOCALAPPDATA\Programs\DCS-ATC"

if (-not (Test-Path "$AtcDir\DcsAtc.exe")) {
    Write-Host "ERROR: DCS-ATC not found at $AtcDir" -ForegroundColor Red
    Write-Host "Please install stock DCS-ATC first from: https://github.com/Iceman1991/DCS-ATC-Release" -ForegroundColor Yellow
    exit 1
}

# Auto-detect Saved Games\DCS or Saved Games\DCS.openbeta
$DcsSavedDir = "$env:USERPROFILE\Saved Games\DCS"
if (-not (Test-Path "$DcsSavedDir\Scripts\DcsAtc") -and (Test-Path "$env:USERPROFILE\Saved Games\DCS.openbeta\Scripts\DcsAtc")) {
    $DcsSavedDir = "$env:USERPROFILE\Saved Games\DCS.openbeta"
}
$ScriptsDir = "$DcsSavedDir\Scripts\DcsAtc"

Write-Host "=== DCS-ATC Warbirds Mod Installer ===" -ForegroundColor Cyan
Write-Host "DCS-ATC:    $AtcDir" -ForegroundColor DarkGray
Write-Host "DCS Saved:  $DcsSavedDir" -ForegroundColor DarkGray

# Stop DcsAtc.exe if running so files can be updated cleanly
Stop-Process -Name "DcsAtc" -Force -ErrorAction SilentlyContinue

# 1. Clean up old files in charts\ subfolder & manage charts-warbirds.jsonc in root
foreach ($old in @("$AtcDir\charts\Normandy.jsonc", "$AtcDir\charts\MarianasWWII.jsonc")) {
    if (Test-Path $old) {
        Remove-Item $old -Force
        Write-Host "Removed unused $old"
    }
}

$TargetCharts = "$AtcDir\charts-warbirds.jsonc"
if ($Uninstall) {
    if (Test-Path $TargetCharts) { Remove-Item $TargetCharts -Force; Write-Host "Removed $TargetCharts" }
} else {
    Copy-Item "$Workspace\charts-warbirds.jsonc" $TargetCharts -Force
    Write-Host "Installed validated WWII charts -> $TargetCharts" -ForegroundColor Green
}

# 2. Clean up old ILS NOTAMs & ensure 1944 Fighter Control GCI CenterSectors in config.jsonc
$CfgPath = "$AtcDir\config.jsonc"
if (Test-Path $CfgPath) {
    $cfg = [IO.File]::ReadAllText($CfgPath)
    $cfgNew = [regex]::Replace($cfg, '(?s)\s*// WARBIRDS MODE: ILS marked unserviceable.*?"Notams":\s*\{.*?\},\s*// WARBIRDS:[^\r\n]*', "`r`n  `"Notams`": {},   // own NOTAMs per airfield")

    if (-not $Uninstall -and $cfgNew -match '"CenterSectors":\s*\[\s*\]') {
        $gciBlock = @"
"CenterSectors": [
    { "Name": "Fighter Control", "Freq": 130.0, "Lat": 50.1, "Lon": 0.2, "RadiusNm": 250, "Side": "", "Gci": true },
    { "Name": "Fighter Control", "Freq": 130.0, "Lat": 14.5, "Lon": 145.2, "RadiusNm": 250, "Side": "", "Gci": true }
  ]
"@
        $cfgNew = [regex]::Replace($cfgNew, '"CenterSectors":\s*\[\s*\]', $gciBlock)
        Write-Host "Configured 1944 Fighter Control GCI radar sectors in $CfgPath" -ForegroundColor Green
    }

    # Ensure DebugLog is enabled so hands-free Warbirds voice commands ("Channel B Azeville", "Clear of traffic", etc.) work out of the box
    if (-not $Uninstall -and $cfgNew -match '"DebugLog":\s*false') {
        $cfgNew = [regex]::Replace($cfgNew, '"DebugLog":\s*false', '"DebugLog": true')
        Write-Host "Enabled DebugLog in $CfgPath (required for hands-free Warbirds voice commands)" -ForegroundColor Green
    }

    if ($cfgNew -ne $cfg) {
        [IO.File]::WriteAllText($CfgPath, $cfgNew)
        Write-Host "Updated $CfgPath" -ForegroundColor Green
    }
}

# 3. Clean up DcsAtcOptions.lua (remove global forceVfr override)
$OptPath = "$ScriptsDir\DcsAtcOptions.lua"
if (Test-Path $OptPath) {
    $optClean = @"
-- DCS-ATC default settings for all missions. Changeable in game: F10 -> ATC -> Settings.
-- To set a single mission differently: trigger "Mission Start" -> DO SCRIPT, e.g.  DCSATC_OPTIONS = { crew = true }
-- DCS-ATC does not spawn aircraft (no AI traffic, tanker, AWACS): it only does the radio for what the mission has.
return {
  crew    = false, -- Ground crew, fuel/ammo trucks, fire truck
}
"@
    [IO.File]::WriteAllText($OptPath, $optClean)
    Write-Host "Restored clean $OptPath" -ForegroundColor Green
}

# 4. Install DcsAtcWarbirds.lua and hook DcsAtcMission.lua cleanly
$MissionLua  = "$ScriptsDir\DcsAtcMission.lua"
$BackupLua   = "$ScriptsDir\DcsAtcMission.lua.bak"
$WarbirdsLua = "$ScriptsDir\DcsAtcWarbirds.lua"

if (Test-Path $MissionLua) {
    $mCur = [IO.File]::ReadAllText($MissionLua)
    if (-not $mCur.Contains('DcsAtcWarbirds.lua')) {
        # Current file is clean stock (fresh install or newly updated DCS-ATC) — refresh backup
        Copy-Item $MissionLua $BackupLua -Force
    } elseif (Test-Path $BackupLua) {
        Copy-Item $BackupLua $MissionLua -Force
    }
} elseif (Test-Path $BackupLua) {
    Copy-Item $BackupLua $MissionLua -Force
}

if ($Uninstall) {
    if (Test-Path $WarbirdsLua) { Remove-Item $WarbirdsLua -Force; Write-Host "Removed $WarbirdsLua" }
    Write-Host "Restored stock DcsAtcMission.lua." -ForegroundColor Yellow
} else {
    Copy-Item "$Workspace\DcsAtcWarbirds.lua" $WarbirdsLua -Force
    Write-Host "Installed $WarbirdsLua" -ForegroundColor Green

    $mText = [IO.File]::ReadAllText($MissionLua)
    $oldLine = '    G = string.format("G;%d;%.0f;%.0f;%d", cover, cl.base or 0, v, ceil)'
    $newLine = '    local wbV, wbC = v, ceil; if DCSATC_WARBIRDS_WEATHER then wbV, wbC = DCSATC_WARBIRDS_WEATHER(v, ceil) end' + "`r`n" +
               '    G = string.format("G;%d;%.0f;%.0f;%d", cover, cl.base or 0, wbV, wbC)'

    if ($mText.Contains($oldLine)) {
        $mText = $mText.Replace($oldLine, $newLine)
    }

    $oldGciLine = '      if gci then D[#D + 1] = "R;" .. side end' + "`r`n" + '    end'
    $newGciLine = '      if gci then D[#D + 1] = "R;" .. side end' + "`r`n" + '    end' + "`r`n" +
                  '    if DCSATC_WARBIRDS_GCI then DCSATC_WARBIRDS_GCI(D, clean) end'
    if ($mText.Contains($oldGciLine)) {
        $mText = $mText.Replace($oldGciLine, $newGciLine)
    } elseif ($mText.Contains('      if gci then D[#D + 1] = "R;" .. side end' + "`n" + '    end')) {
        $mText = $mText.Replace('      if gci then D[#D + 1] = "R;" .. side end' + "`n" + '    end',
                                '      if gci then D[#D + 1] = "R;" .. side end' + "`n" + '    end' + "`n" + '    if DCSATC_WARBIRDS_GCI then DCSATC_WARBIRDS_GCI(D, clean) end')
    }

    $loaderLine = 'pcall(function() local f = lfs.writedir() .. "Scripts\\DcsAtc\\DcsAtcWarbirds.lua" if lfs.attributes(f) then dofile(f) end end)   -- DCS-ATC Warbirds'
    if (-not $mText.Contains('DcsAtcWarbirds.lua')) {
        $mText = $mText.TrimEnd() + "`r`n`r`n" + $loaderLine + "`r`n"
    }
    [IO.File]::WriteAllText($MissionLua, $mText)
    Write-Host "Hooked $MissionLua (Weather + 1944 Coastal GCI Radar hooks -> DcsAtcWarbirds.lua)" -ForegroundColor Green
}

# 4b. Install DcsAtcWarbirdsWing.lua (1944 USAAF Ground Crew / Crew Chief menu-free dispatcher)
$WingLua        = "$ScriptsDir\DcsAtcWing.lua"
$WingBackupLua  = "$ScriptsDir\DcsAtcWing.lua.bak"
$WarbirdsWing   = "$ScriptsDir\DcsAtcWarbirdsWing.lua"

if (Test-Path $WingLua) {
    $wCur = [IO.File]::ReadAllText($WingLua)
    if (-not $wCur.Contains('DcsAtcWarbirdsWing.lua')) {
        Copy-Item $WingLua $WingBackupLua -Force
    } elseif (Test-Path $WingBackupLua) {
        Copy-Item $WingBackupLua $WingLua -Force
    }
} elseif (Test-Path $WingBackupLua) {
    Copy-Item $WingBackupLua $WingLua -Force
}

if ($Uninstall) {
    if (Test-Path $WarbirdsWing) { Remove-Item $WarbirdsWing -Force; Write-Host "Removed $WarbirdsWing" }
    Write-Host "Restored stock DcsAtcWing.lua." -ForegroundColor Yellow
} elseif (Test-Path $WingLua) {
    Copy-Item "$Workspace\DcsAtcWarbirdsWing.lua" $WarbirdsWing -Force
    Write-Host "Installed $WarbirdsWing" -ForegroundColor Green

    $wText = [IO.File]::ReadAllText($WingLua)
    $wLoader = "pcall(function() local f = lfs.writedir() .. 'Scripts/DcsAtc/DcsAtcWarbirdsWing.lua' if lfs.attributes(f) then dofile(f) end end)   -- DCS-ATC Warbirds Crew"
    if (-not $wText.Contains('DcsAtcWarbirdsWing.lua')) {
        $wText = $wText.TrimEnd() + "`r`n`r`n" + $wLoader + "`r`n"
    }
    [IO.File]::WriteAllText($WingLua, $wText)
    Write-Host "Hooked $WingLua (1-line hook to DcsAtcWarbirdsWing.lua)" -ForegroundColor Green
}

# 4c. Ensure DcsAtcHook.lua is 100% stock (restores backup if upgrading from an earlier build) & clear any old custom wheel cache
$HookLua       = "$DcsSavedDir\Scripts\Hooks\DcsAtcHook.lua"
$HookBackupLua = "$DcsSavedDir\Scripts\Hooks\DcsAtcHook.lua.bak"
if ((Test-Path $HookLua) -and (Test-Path $HookBackupLua)) {
    $hCur = [IO.File]::ReadAllText($HookLua)
    if ($hCur.Contains('warbirds.on')) {
        Copy-Item $HookBackupLua $HookLua -Force
        Write-Host "Restored 100% stock $HookLua" -ForegroundColor Green
    }
}
$WheelTmpDir = "$env:TEMP\DcsAtc-Wheel"
if (Test-Path $WheelTmpDir) {
    Remove-Item "$WheelTmpDir\warbirds.on", "$WheelTmpDir\wb1944*.png" -Force -ErrorAction SilentlyContinue
}

# 5. Install DcsAtcWarbirds.dll & register STARTUP_HOOKS in DcsAtc.exe
$ExePath    = "$AtcDir\DcsAtc.exe"
$ExeBackup  = "$AtcDir\DcsAtc.exe.bak"
$TargetDll  = "$AtcDir\DcsAtcWarbirds.dll"

function Test-ExeHasWarbirdsHook([string]$Path) {
    if (-not (Test-Path $Path)) { return $false }
    $fs = [IO.File]::OpenRead($Path)
    try {
        $len = [Math]::Min(65536, $fs.Length)
        $buf = New-Object byte[] $len
        $fs.Seek($fs.Length - $len, [IO.SeekOrigin]::Begin) | Out-Null
        $fs.Read($buf, 0, $len) | Out-Null
        return [Text.Encoding]::ASCII.GetString($buf).Contains('DcsAtcWarbirds.dll')
    } finally { $fs.Dispose() }
}

if (Test-Path $ExePath) {
    if (-not (Test-ExeHasWarbirdsHook $ExePath)) {
        # Current DcsAtc.exe is clean stock (fresh install or newly updated DCS-ATC) — refresh backup
        Copy-Item $ExePath $ExeBackup -Force
        Write-Host "Backed up stock DcsAtc.exe -> $ExeBackup" -ForegroundColor Cyan
    } elseif (Test-Path $ExeBackup) {
        Copy-Item $ExeBackup $ExePath -Force
    }
} elseif (Test-Path $ExeBackup) {
    Copy-Item $ExeBackup $ExePath -Force
}

if ($Uninstall) {
    if (Test-Path $TargetDll) { Remove-Item $TargetDll -Force; Write-Host "Removed $TargetDll" }
    Write-Host "Restored 100% stock $ExePath from backup." -ForegroundColor Yellow
} else {
    Copy-Item "$Workspace\DcsAtcWarbirds.dll" $TargetDll -Force
    Write-Host "Installed $TargetDll" -ForegroundColor Green

    $bytes = [IO.File]::ReadAllBytes($ExePath)
    $pat = [Text.Encoding]::ASCII.GetBytes([char]0x19 + "DcsAtc.runtimeconfig.json")
    $idx = -1
    for ($i = $bytes.Length - 65536; $i -lt $bytes.Length - $pat.Length; $i++) {
        if ($bytes[$i] -eq 0x19 -and $bytes[$i+1] -eq 0x44) {
            $match = $true
            for ($j = 0; $j -lt $pat.Length; $j++) {
                if ($bytes[$i+$j] -ne $pat[$j]) { $match = $false; break }
            }
            if ($match) { $idx = $i; break }
        }
    }
    if ($idx -lt 0) { throw "Could not find DcsAtc.runtimeconfig.json entry in DcsAtc.exe" }

    $rcOff = [BitConverter]::ToInt64($bytes, $idx - 25)
    $rcLen = [BitConverter]::ToInt64($bytes, $idx - 17)
    $oldJson = [Text.Encoding]::UTF8.GetString($bytes, $rcOff, $rcLen)
    $dllEsc  = $TargetDll.Replace('\', '\\')
    $newJson = $oldJson.Replace('"configProperties": {', "`"configProperties`": {`r`n      `"STARTUP_HOOKS`": `"$dllEsc`",")
    $newJsonBytes = [Text.Encoding]::UTF8.GetBytes($newJson)

    $newOff = [int64]$bytes.Length
    $newLen = [int64]$newJsonBytes.Length

    # Update both the bundle header pointer and the manifest entry pointer for runtimeconfig.json
    $targetPair = New-Object byte[] 16
    [Array]::Copy([BitConverter]::GetBytes($rcOff), 0, $targetPair, 0, 8)
    [Array]::Copy([BitConverter]::GetBytes($rcLen), 0, $targetPair, 8, 8)

    $patchedCount = 0
    for ($i = $bytes.Length - 65536; $i -lt $bytes.Length - 16; $i++) {
        $match = $true
        for ($j = 0; $j -lt 16; $j++) {
            if ($bytes[$i+$j] -ne $targetPair[$j]) { $match = $false; break }
        }
        if ($match) {
            [Array]::Copy([BitConverter]::GetBytes($newOff), 0, $bytes, $i, 8)
            [Array]::Copy([BitConverter]::GetBytes($newLen), 0, $bytes, $i + 8, 8)
            $patchedCount++
        }
    }

    $out = New-Object byte[] ($bytes.Length + $newJsonBytes.Length)
    [Array]::Copy($bytes, 0, $out, 0, $bytes.Length)
    [Array]::Copy($newJsonBytes, 0, $out, $bytes.Length, $newJsonBytes.Length)
    [IO.File]::WriteAllBytes($ExePath, $out)
    Write-Host "Registered DcsAtcWarbirds.dll STARTUP_HOOKS in $ExePath ($patchedCount header pointers updated)" -ForegroundColor Green
}

# 6. Install 1944 USAAF Kneeboard Cards (auto-synced in WWII mode by DcsAtcWarbirds.dll)
$KbSrcDir = "$Workspace\warbirds-kneeboard"
$KbAtcDir = "$AtcDir\warbirds-kneeboard"
$KbDcsDir = "$DcsSavedDir\Kneeboard"

if ($Uninstall) {
    if (Test-Path $KbAtcDir) { Remove-Item $KbAtcDir -Recurse -Force; Write-Host "Removed $KbAtcDir" }
} elseif (Test-Path $KbSrcDir) {
    New-Item -ItemType Directory -Path $KbAtcDir -Force | Out-Null
    Remove-Item "$KbAtcDir\ATC-*.png" -Force -ErrorAction SilentlyContinue
    Copy-Item "$KbSrcDir\*.png" $KbAtcDir -Force
    Write-Host "Installed 1944 USAAF kneeboard templates -> $KbAtcDir" -ForegroundColor Green
    if (Test-Path $KbDcsDir) {
        Remove-Item "$KbDcsDir\ATC-*.png" -Force -ErrorAction SilentlyContinue
        Copy-Item "$KbSrcDir\*.png" $KbDcsDir -Force
        Write-Host "Updated active DCS Kneeboard pages (cleaned old ATC-* pages) -> $KbDcsDir" -ForegroundColor Green
    }
}

# 7. Install 1944 WWII SCR-522 Tube-Radio Audio Filter Wrapper (tools\ffmpeg\ffmpeg.exe)
$FfmpegDir   = "$AtcDir\tools\ffmpeg"
$FfmpegExe   = "$FfmpegDir\ffmpeg.exe"
$FfmpegStock = "$FfmpegDir\ffmpeg-stock.exe"
$FfmpegWrap  = "$Workspace\FfmpegWarbirds.exe"

if (Test-Path $FfmpegDir) {
    if (-not (Test-Path $FfmpegStock) -and (Test-Path $FfmpegExe) -and ((Get-Item $FfmpegExe).Length -gt 1000000)) {
        Copy-Item $FfmpegExe $FfmpegStock -Force
        Write-Host "Backed up stock ffmpeg -> $FfmpegStock" -ForegroundColor Cyan
    }
    if ($Uninstall) {
        if (Test-Path $FfmpegStock) {
            Copy-Item $FfmpegStock $FfmpegExe -Force
            Remove-Item $FfmpegStock -Force
            Write-Host "Restored stock $FfmpegExe" -ForegroundColor Yellow
        }
    } elseif ((Test-Path $FfmpegWrap) -and (Test-Path $FfmpegStock)) {
        Copy-Item $FfmpegWrap $FfmpegExe -Force
        Write-Host "Installed 1944 WWII SCR-522 radio audio wrapper -> $FfmpegExe" -ForegroundColor Green
    }
    # Clear cached MP3s so transmissions synthesize fresh with the active audio filter
    Remove-Item "$AtcDir\tmp\cache\*.mp3", "$AtcDir\tmp\atis-*.mp3" -Force -ErrorAction SilentlyContinue
}

Write-Host "=== Done! ===" -ForegroundColor Cyan

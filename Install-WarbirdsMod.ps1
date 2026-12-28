# ============================================================================
# Install-WarbirdsMod.ps1 — Standalone All-in-One Installer & Updater
#   DCS-ATC Warbirds (1944 USAAF Edition)
#   Powered by Iceman1991's DCS-ATC (now DCS Theatre Control)
# ============================================================================
# Run normally to install or update (auto-downloads verified DCS-ATC v0.23.6-alpha
# into its own side-by-side folder for first-time users, or updates an existing
# v0.23.6-alpha Warbirds installation in place).
# Run with -Uninstall to remove Warbirds files and shortcuts.
# ============================================================================
param(
    [switch]$Uninstall,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'

$Workspace       = Split-Path -Parent $MyInvocation.MyCommand.Path
$StandaloneDir   = "$env:LOCALAPPDATA\Programs\DCS-ATC-Warbirds"
$LegacyDir       = "$env:LOCALAPPDATA\Programs\DCS-ATC"
$PinnedAtcVer    = "0.23.6-alpha"
$PinnedTags      = @("v0.23.6-alpha", "0.23.6-alpha")
$UpstreamRepoApi = "https://api.github.com/repos/Iceman1991/DCS-ATC-Release/releases"
$UpstreamWebUrl  = "https://github.com/Iceman1991/DCS-ATC-Release/releases?q=0.23.6-alpha"

# Auto-detect Saved Games\DCS or Saved Games\DCS.openbeta
$DcsSavedDir = "$env:USERPROFILE\Saved Games\DCS"
if (-not (Test-Path "$DcsSavedDir\Scripts\DcsAtc") -and (Test-Path "$env:USERPROFILE\Saved Games\DCS.openbeta\Scripts\DcsAtc")) {
    $DcsSavedDir = "$env:USERPROFILE\Saved Games\DCS.openbeta"
}
$ScriptsDir = "$DcsSavedDir\Scripts\DcsAtc"

function Test-IsModernOfficialDir([string]$Dir) {
    if (-not (Test-Path $Dir)) { return $false }
    if (Test-Path "$Dir\DcsTheatreControl.exe") { return $true }
    $verFile = "$ScriptsDir\DcsAtcVersion.txt"
    if ((Test-Path $verFile) -and ($Dir -eq $LegacyDir) -and -not (Test-Path "$Dir\DcsAtcWarbirds.dll")) {
        $v = (Get-Content $verFile -Raw).Trim()
        if ($v -match '^(\d+)\.(\d+)' -and (([int]$Matches[1] -gt 0) -or ([int]$Matches[2] -ge 90))) {
            return $true
        }
    }
    return $false
}

# Pick target directory:
# 1. Existing standalone folder (%LOCALAPPDATA%\Programs\DCS-ATC-Warbirds)
# 2. Existing v0.23.x folder (%LOCALAPPDATA%\Programs\DCS-ATC) — seamless upgrade for existing users
# 3. Fresh standalone folder (%LOCALAPPDATA%\Programs\DCS-ATC-Warbirds) — zero collision with official DCS Theatre Control!
$AtcDir = $StandaloneDir
if (Test-Path "$StandaloneDir\DcsAtc.exe") {
    $AtcDir = $StandaloneDir
} elseif ((Test-Path "$LegacyDir\DcsAtc.exe") -and -not (Test-IsModernOfficialDir $LegacyDir)) {
    $AtcDir = $LegacyDir
} else {
    $AtcDir = $StandaloneDir
}

function Install-BaseDcsAtc([string]$TargetDir) {
    Write-Host ""
    Write-Host "Setting up standalone DCS-ATC Warbirds engine (DCS-ATC v$PinnedAtcVer by Iceman1991)..." -ForegroundColor Cyan
    Write-Host "Install folder: $TargetDir" -ForegroundColor DarkGray

    # 1. Check for a local offline installer placed next to Install.bat
    $localExe = Get-ChildItem -Path $Workspace -Filter "DCS-ATC*.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($localExe) {
        Write-Host "Found local installer: $($localExe.Name)" -ForegroundColor Cyan
        Write-Host "Launching Setup (defaults to $TargetDir) — complete the prompt, then Warbirds will configure automatically..." -ForegroundColor Green
        Start-Process -FilePath $localExe.FullName -ArgumentList "/DIR=`"$TargetDir`"" -Wait
        return (Test-Path "$TargetDir\DcsAtc.exe") -or ((Test-Path "$LegacyDir\DcsAtc.exe") -and -not (Test-IsModernOfficialDir $LegacyDir))
    }

    # 2. 1-click download of the verified v0.23.6-alpha engine from Iceman1991's GitHub Release
    $ans = Read-Host "Download and install the verified DCS-ATC v$PinnedAtcVer engine from Iceman1991's GitHub now? [Y/n]"
    if ($ans -and $ans.Trim() -match '^[Nn]') {
        Write-Host "Cancelled. You can download DCS-ATC v$PinnedAtcVer manually from: $UpstreamWebUrl" -ForegroundColor Yellow
        return $false
    }

    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $headers = @{ 'User-Agent' = 'DCS-ATC-Warbirds-Installer' }
        $rel = $null
        foreach ($tag in $PinnedTags) {
            try {
                $rel = Invoke-RestMethod -Uri "$UpstreamRepoApi/tags/$tag" -Headers $headers -TimeoutSec 20
                if ($rel) { break }
            } catch { }
        }
        if (-not $rel) {
            $allRels = Invoke-RestMethod -Uri "${UpstreamRepoApi}?per_page=100" -Headers $headers -TimeoutSec 20
            $rel = $allRels | Where-Object { $_.tag_name -like "*$PinnedAtcVer*" -or $_.name -like "*$PinnedAtcVer*" } | Select-Object -First 1
        }
        if (-not $rel -or -not $rel.assets) {
            throw "Release $PinnedAtcVer not found on GitHub."
        }

        # Prefer full Setup .exe or full DCS-ATC.zip (NEVER the Update-only package!)
        $asset = $rel.assets | Where-Object { $_.name -match 'Setup.*\.exe$' -and $_.name -notmatch 'Update' } | Select-Object -First 1
        if (-not $asset) {
            $asset = $rel.assets | Where-Object { $_.name -match '^DCS-ATC\.zip$' } | Select-Object -First 1
        }
        if (-not $asset) {
            $asset = $rel.assets | Where-Object { $_.name -match '\.zip$' -and $_.name -notmatch 'Update' } | Select-Object -First 1
        }
        if (-not $asset) {
            throw "No full installer asset found in release $($rel.tag_name)."
        }

        $dlPath = Join-Path $env:TEMP $asset.name
        Write-Host "Downloading $($asset.name) ($([Math]::Round($asset.size / 1MB, 1)) MB) from GitHub..." -ForegroundColor Cyan
        $curlExe = "$env:SystemRoot\System32\curl.exe"
        if (Test-Path $curlExe) {
            & $curlExe -fL --progress-bar -A "DCS-ATC-Warbirds-Installer" -o $dlPath $asset.browser_download_url
            if ($LASTEXITCODE -ne 0) { throw "Download failed (curl exit code $LASTEXITCODE)." }
        } else {
            $prevProg = $ProgressPreference
            $ProgressPreference = 'SilentlyContinue'
            try {
                Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $dlPath -Headers $headers -UseBasicParsing
            } finally {
                $ProgressPreference = $prevProg
            }
        }

        if ($asset.name -match '\.exe$') {
            Write-Host "Running $($asset.name) (folder: $TargetDir) — finish the setup wizard, then Warbirds will configure automatically..." -ForegroundColor Green
            Start-Process -FilePath $dlPath -ArgumentList "/DIR=`"$TargetDir`"" -Wait
        } elseif ($asset.name -match '\.zip$') {
            $stageDir = Join-Path $env:TEMP "DCS-ATC-v$PinnedAtcVer-Stage"
            if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
            Write-Host "Extracting $($asset.name) (please wait)..." -ForegroundColor Cyan
            $prevExpProg = $ProgressPreference
            $ProgressPreference = 'SilentlyContinue'
            try {
                Expand-Archive -Path $dlPath -DestinationPath $stageDir -Force
            } finally {
                $ProgressPreference = $prevExpProg
            }

            $setupExe = Get-ChildItem -Path $stageDir -Recurse -Filter "*Setup*.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($setupExe) {
                Write-Host "Launching $($setupExe.Name) (folder: $TargetDir) — finish the setup wizard, then Warbirds will configure automatically..." -ForegroundColor Green
                Start-Process -FilePath $setupExe.FullName -ArgumentList "/DIR=`"$TargetDir`"" -Wait
            } elseif (Test-Path "$stageDir\DcsAtc.exe") {
                New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
                Copy-Item "$stageDir\*" $TargetDir -Recurse -Force
            } else {
                throw "Unexpected archive layout in $($asset.name) (no Setup.exe or DcsAtc.exe found)."
            }
            Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
        }
        Remove-Item $dlPath -Force -ErrorAction SilentlyContinue
        return (Test-Path "$TargetDir\DcsAtc.exe") -or ((Test-Path "$LegacyDir\DcsAtc.exe") -and -not (Test-IsModernOfficialDir $LegacyDir))
    } catch {
        Write-Host "Could not auto-download DCS-ATC v${PinnedAtcVer}: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "Manual fallback: download DCS-ATC v$PinnedAtcVer from $UpstreamWebUrl" -ForegroundColor Yellow
        Write-Host "(Or drop the DCS-ATC Setup .exe next to Install.bat and run Install.bat again.)" -ForegroundColor DarkGray
        return $false
    }
}

if (-not (Test-Path "$AtcDir\DcsAtc.exe")) {
    if ($Uninstall) {
        Write-Host "DCS-ATC Warbirds not found at $AtcDir — nothing to uninstall." -ForegroundColor Yellow
        exit 0
    }
    if (-not (Install-BaseDcsAtc $AtcDir)) {
        exit 1
    }
    if (-not (Test-Path "$AtcDir\DcsAtc.exe") -and (Test-Path "$LegacyDir\DcsAtc.exe") -and -not (Test-IsModernOfficialDir $LegacyDir)) {
        $AtcDir = $LegacyDir
    }
}

# Re-check Saved Games path after fresh install
if (-not (Test-Path "$DcsSavedDir\Scripts\DcsAtc") -and (Test-Path "$env:USERPROFILE\Saved Games\DCS.openbeta\Scripts\DcsAtc")) {
    $DcsSavedDir = "$env:USERPROFILE\Saved Games\DCS.openbeta"
    $ScriptsDir  = "$DcsSavedDir\Scripts\DcsAtc"
}

# Safety guard: never overwrite an official DCS Theatre Control v0.90+ / 1.0+ installation
if (-not $Uninstall -and -not $Force -and (Test-IsModernOfficialDir $AtcDir)) {
    Write-Host ""
    Write-Host "WARNING: Detected official DCS Theatre Control / DCS-ATC v0.90+ in $AtcDir." -ForegroundColor Yellow
    Write-Host "This standalone WWII edition is built for DCS-ATC v$PinnedAtcVer and should not overwrite official v0.90+." -ForegroundColor Yellow
    $cont = Read-Host "Continue anyway? [y/N] (Recommended: press Enter to cancel)"
    if ($cont -notmatch '^[Yy]') {
        Write-Host "Cancelled — your official installation was not modified." -ForegroundColor Green
        exit 0
    }
}

Write-Host "=== DCS-ATC Warbirds (1944 USAAF Edition) ===" -ForegroundColor Cyan
Write-Host "Powered by Iceman1991's DCS-ATC (now DCS Theatre Control)" -ForegroundColor DarkGray
Write-Host "Install Dir: $AtcDir" -ForegroundColor DarkGray
Write-Host "DCS Saved:   $DcsSavedDir" -ForegroundColor DarkGray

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

    # Disable upstream UpdateCheck so standalone WWII users are never nagged to overwrite their pinned v0.23.6-alpha engine
    if (-not $Uninstall -and $cfgNew -match '"UpdateCheck":\s*true') {
        $cfgNew = [regex]::Replace($cfgNew, '"UpdateCheck":\s*true', '"UpdateCheck": false')
        Write-Host "Disabled upstream UpdateCheck in $CfgPath (keeps standalone Warbirds engine pinned)" -ForegroundColor Green
    } elseif ($Uninstall -and $cfgNew -match '"UpdateCheck":\s*false') {
        $cfgNew = [regex]::Replace($cfgNew, '"UpdateCheck":\s*false', '"UpdateCheck": true')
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
} elseif (Test-Path $MissionLua) {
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

    $oldGunsLine = '      if isAi(u) then evt(string.format("X;guns;%s;%s;%d;%s;%s", uname(u), gname(u), u:getCoalition(), uname(t), air(t) and "air" or "ground")) end'
    $newGunsLine = '      if isAi(u) and not (DCSATC_WARBIRDS_SKIP_GUNS and DCSATC_WARBIRDS_SKIP_GUNS()) then evt(string.format("X;guns;%s;%s;%d;%s;%s", uname(u), gname(u), u:getCoalition(), uname(t), air(t) and "air" or "ground")) end'
    if ($mText.Contains($oldGunsLine)) {
        $mText = $mText.Replace($oldGunsLine, $newGunsLine)
    }

    $loaderLine = 'pcall(function() local f = lfs.writedir() .. "Scripts\\DcsAtc\\DcsAtcWarbirds.lua" if lfs.attributes(f) then dofile(f) end end)   -- DCS-ATC Warbirds'
    if (-not $mText.Contains('DcsAtcWarbirds.lua')) {
        $mText = $mText.TrimEnd() + "`r`n`r`n" + $loaderLine + "`r`n"
    }
    [IO.File]::WriteAllText($MissionLua, $mText)
    Write-Host "Hooked $MissionLua (Weather + 1944 Coastal GCI Radar + WWII Guns-Spam Guard -> DcsAtcWarbirds.lua)" -ForegroundColor Green
} else {
    New-Item -ItemType Directory -Path $ScriptsDir -Force | Out-Null
    Copy-Item "$Workspace\DcsAtcWarbirds.lua" $WarbirdsLua -Force
    Write-Host "Note: $MissionLua not yet created. Launch DCS-ATC Warbirds once, then re-run Install.bat to finish hooking Lua." -ForegroundColor Yellow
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

# 8. Desktop Shortcuts (DCS-ATC Warbirds & DCS-ATC Warbirds Settings) + Custom 1944 Icon
$DesktopDir = [Environment]::GetFolderPath('Desktop')
$LnkMain    = Join-Path $DesktopDir "DCS-ATC Warbirds.lnk"
$LnkSet     = Join-Path $DesktopDir "DCS-ATC Warbirds Settings.lnk"
$IconSrc    = "$Workspace\warbirds.ico"
$IconDst    = "$AtcDir\warbirds.ico"

if ($Uninstall) {
    Remove-Item $LnkMain, $LnkSet, $IconDst -Force -ErrorAction SilentlyContinue
} else {
    if (Test-Path $IconSrc) {
        Copy-Item $IconSrc $IconDst -Force
    }
    try {
        $wsh = New-Object -ComObject WScript.Shell
        $s1 = $wsh.CreateShortcut($LnkMain)
        $s1.TargetPath = "$AtcDir\DcsAtc.exe"
        $s1.WorkingDirectory = $AtcDir
        $s1.Description = "DCS-ATC Warbirds (1944 USAAF Edition)"
        if (Test-Path $IconDst) { $s1.IconLocation = "$IconDst,0" }
        $s1.Save()

        $s2 = $wsh.CreateShortcut($LnkSet)
        $s2.TargetPath = "$AtcDir\DcsAtc.exe"
        $s2.Arguments = "--settings"
        $s2.WorkingDirectory = $AtcDir
        $s2.Description = "DCS-ATC Warbirds Settings"
        if (Test-Path $IconDst) { $s2.IconLocation = "$IconDst,0" }
        $s2.Save()
        Write-Host "Created Desktop shortcuts with 1944 USAAF icon -> DCS-ATC Warbirds & DCS-ATC Warbirds Settings" -ForegroundColor Green
    } catch { }
}

if (-not $Uninstall -and (Test-Path "$DcsSavedDir\Scripts\Hooks\DcsTheatreControlHook.lua")) {
    Write-Host ""
    Write-Host "NOTE: Official DCS Theatre Control hook detected in Saved Games\DCS\Scripts\Hooks\." -ForegroundColor Yellow
    Write-Host "Do not run DCS Theatre Control and DCS-ATC Warbirds simultaneously in the same DCS session." -ForegroundColor Yellow
}

Write-Host "=== Done! Launch 'DCS-ATC Warbirds' from your Desktop (or start DCS to auto-launch). ===" -ForegroundColor Cyan

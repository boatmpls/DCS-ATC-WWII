# ============================================================================
# Check-Privacy.ps1 — Pre-Release Privacy & Secret Scanner
# ============================================================================
# Scans repository text files for leaked local user paths, API keys, tokens,
# or optional custom strings passed via -ExtraTerms. Exits non-zero on hits.
# ============================================================================
param(
    [string[]]$ExtraTerms = @()
)
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SkipDirs  = @('.git', 'bin', 'obj', 'release', '.vs', '.venv', '__pycache__')
$TextExts  = @('.cs', '.csproj', '.lua', '.ps1', '.bat', '.cmd', '.md', '.txt', '.html', '.htm', '.json', '.jsonc', '.yml', '.yaml', '.xml', '.gitignore')

$Patterns = @(
    @{ Name = 'Windows user profile path'; Regex = '[A-Za-z]:[\\/]Users[\\/][A-Za-z0-9._-]+' },
    @{ Name = 'Unix home path';            Regex = '(/Users/|/home/)[A-Za-z0-9._-]+' },
    @{ Name = 'Google API key';            Regex = 'AIza[0-9A-Za-z_\-]{20,}' },
    @{ Name = 'OpenAI / secret key';       Regex = '\bsk-[0-9A-Za-z]{20,}\b' },
    @{ Name = 'GitHub token';              Regex = '\b(ghp|gho|ghu|ghs|ghr)_[0-9A-Za-z]{20,}\b|github_pat_[0-9A-Za-z_]{20,}' },
    @{ Name = 'AWS Access Key';            Regex = '\bAKIA[0-9A-Z]{16}\b' },
    @{ Name = 'Private API key var';       Regex = '\b(GEMINI_API_KEY|OPENAI_API_KEY|ANTHROPIC_API_KEY)\b' },
    @{ Name = 'Private companion ref';     Regex = 'Gemini-Live|DCS-Gemini-Live' }
)

foreach ($term in $ExtraTerms) {
    if (-not [string]::IsNullOrWhiteSpace($term)) {
        $Patterns += @{ Name = "Custom term '$term'"; Regex = [regex]::Escape($term); IsCustom = $true }
    }
}

$files = Get-ChildItem -Path $Root -Recurse -File | Where-Object {
    $rel = $_.FullName.Substring($Root.Length).TrimStart('\', '/')
    $top = ($rel -split '[\\/]')[0]
    if ($SkipDirs -contains $top) { return $false }
    if ($_.Name -eq 'Check-Privacy.ps1' -or $_.Name -eq 'GEMINI.md') { return $false }
    return ($TextExts -contains $_.Extension.ToLowerInvariant()) -or ($_.Name -eq '.gitignore')
}

$hits = 0
foreach ($f in $files) {
    $rel = $f.FullName.Substring($Root.Length).TrimStart('\', '/')
    $lines = [IO.File]::ReadAllLines($f.FullName)
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        $lineNoPublicRepoUrl = $line -replace 'https://github\.com/boatmpls/(DCS-ATC-Warbirds|Warclock-1944)[^\s\)"''<>]*', ''
        foreach ($p in $Patterns) {
            $targetLine = if ($p.IsCustom) { $lineNoPublicRepoUrl } else { $line }
            if ($targetLine -match $p.Regex) {
                Write-Host "[PRIVACY HIT] $($p.Name) in ${rel}:$($i + 1)" -ForegroundColor Red
                Write-Host "    $($line.Trim())" -ForegroundColor DarkYellow
                $hits++
            }
        }
    }
}

if ($hits -gt 0) {
    Write-Host "FAILED: Found $hits privacy/secret hit(s). Clean before publishing!" -ForegroundColor Red
    exit 1
}

Write-Host "PASSED: Scanned $($files.Count) repository files — 0 privacy/secret hits." -ForegroundColor Green
exit 0

<#
.SYNOPSIS
Sets the release version in one command (3 December 2026, your "is there a way to bump from 0.5.3 to 1.0.00 in 1 command?").

.DESCRIPTION
Writes the version into every place that names it:
  - <VersionPrefix> in src\MODAC2.csproj (the server and the Player inherit it) and in tools\Remaster\Remaster.csproj;
  - the "version" of each patch note in site\patches.json that is not yet published, so site\deploy.ps1 stamps it
    (AGENTS.md: patches.json's version must equal <VersionPrefix>).
The build count is not touched: build.cmd raises it on its own. Run .\build.cmd afterwards. The 1.0.00 release is 1.0.0 here
(AGENTS.md: three numbers, 1.0.0 stands for 1.0.00).

.EXAMPLE
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Set-Version.ps1 1.0.0 -WhatIf
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Set-Version.ps1 1.0.0
#>
param(
    [Parameter(Mandatory = $true, Position = 0)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [switch]$WhatIf
)
$ErrorActionPreference = 'Stop'
# 1.0.00 is written 1.0.0 (AGENTS.md): each part as a plain number.
$requested = $Version
$Version = ($Version.Split('.') | ForEach-Object { [string][int]$_ }) -join '.'
if ($Version -ne $requested) { "($requested is written $Version.)" }
$root = Split-Path $PSScriptRoot -Parent
$current = $null
$utf8 = New-Object Text.UTF8Encoding($false)

foreach ($relative in @('src\MODAC2.csproj', 'tools\Remaster\Remaster.csproj')) {
    $path = Join-Path $root $relative
    $text = [IO.File]::ReadAllText($path)
    $found = [regex]::Matches($text, '<VersionPrefix>([^<]*)</VersionPrefix>')
    if ($found.Count -ne 1) { throw "$relative holds $($found.Count) <VersionPrefix> elements, not one; nothing was changed." }
    if ($relative -eq 'src\MODAC2.csproj') { $current = $found[0].Groups[1].Value }
    "{0}: {1} -> {2}" -f $relative, $found[0].Groups[1].Value, $Version
    if (-not $WhatIf) { [IO.File]::WriteAllText($path, $text.Replace($found[0].Value, "<VersionPrefix>$Version</VersionPrefix>"), $utf8) }
}

$patchesPath = Join-Path $root 'site\patches.json'
$patches = @((Get-Content $patchesPath -Raw -Encoding UTF8 | ConvertFrom-Json) | ForEach-Object { $_ })
# Only the current version's notes not yet published (the old notes from before the stamps have none and stay as they are).
$pending = @($patches | Where-Object { [string]$_.version -eq $current -and
    (-not ($_.PSObject.Properties.Name -contains 'published') -or [string]::IsNullOrEmpty([string]$_.published)) })
foreach ($patch in $pending) {
    "site\patches.json build {0}: {1} -> {2}" -f $patch.build, $patch.version, $Version
    $patch.version = $Version
}
if ($pending.Count -eq 0) { "site\patches.json: no unpublished note of $current; give the next build's note version $Version." }
elseif (-not $WhatIf) { [IO.File]::WriteAllText($patchesPath, (ConvertTo-Json @($patches) -Depth 3), $utf8) }

if ($WhatIf) { "(-WhatIf: nothing was written.)" } else { "Version set to $Version. Next: .\build.cmd" }

param([switch]$Quiet)
# Removes a MOD-AC2 program installed by Setup.ps1 (Settings > Apps > Installed apps > Uninstall): the program's folder, its Start menu and
# desktop shortcuts and its entry. The worlds, characters and World Craft edits it made are kept (they are in their own folders).
$ErrorActionPreference = 'Stop'
$here = (Resolve-Path -LiteralPath $PSScriptRoot).Path.TrimEnd('\')
$marker = Get-ChildItem -LiteralPath $here -Filter '*-package.json' -File | Select-Object -First 1
if (-not $marker) { throw 'This folder is not an installed MOD-AC2 program.' }
$info = Get-Content -LiteralPath $marker.FullName -Raw | ConvertFrom-Json
$name = [string]$info.Name; $product = [string]$info.Product
if ($here -ne (Join-Path $env:LOCALAPPDATA "Programs\$name")) { throw "Only an installed copy (in $env:LOCALAPPDATA\Programs) is removed this way." }
$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($here + '\', [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) { throw "$name is running. Close it, then uninstall again." }
if (-not $Quiet -and (Read-Host "Remove $name from this PC? Your worlds and saves stay. (Y/N)") -notmatch '^[Yy]') { exit 1 }

$desktopFolder = if ($env:MOD_AC2S_DESKTOP) { $env:MOD_AC2S_DESKTOP } else { [Environment]::GetFolderPath('DesktopDirectory') }
foreach ($link in @((Join-Path ([Environment]::GetFolderPath('Programs')) "MOD-AC2\$name.lnk"), (Join-Path $desktopFolder "$name.lnk"))) {
    if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link -Force }
}
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'MOD-AC2'
if ((Test-Path -LiteralPath $menu) -and -not (Get-ChildItem -LiteralPath $menu -Force)) { Remove-Item -LiteralPath $menu -Force }
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$product" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA "$product\shortcut.txt") -Force -ErrorAction SilentlyContinue
Set-Location -LiteralPath $env:TEMP
Remove-Item -LiteralPath $here -Recurse -Force
Write-Host "$name is removed. Your worlds and saves are where they were."

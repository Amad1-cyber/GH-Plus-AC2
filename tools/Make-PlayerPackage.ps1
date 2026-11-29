param(
    [string]$PlayerDir = '',    # the built player program (default: dist\player next to this folder)
    [string]$OutputDir = ''     # where the folder and the zip go (default: release\ next to this folder)
)
# Makes the download for players: MOD-AC2S Player alone (no server, no world, no host controls), its guide and the licence of
# the library it uses. The player's PC needs the .NET 10 Desktop Runtime and the 2002 game.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($PlayerDir -eq '') { $PlayerDir = Join-Path $project 'dist\player' }
if ($OutputDir -eq '') { $OutputDir = Join-Path $project 'release' }
$exe = Join-Path $PlayerDir 'MOD-AC2S Player.exe'
if (-not (Test-Path $exe)) { throw "No built player program in $PlayerDir. Run build.cmd first." }
$parts = (Get-Item $exe).VersionInfo.FileVersion.Split('.')
if ($parts.Count -ne 4) { throw "Unexpected player version '$((Get-Item $exe).VersionInfo.FileVersion)'." }
$name = "MOD-AC2S-Player-$($parts[0]).$($parts[1]).$($parts[2])-build$($parts[3])"
$stage = Join-Path $OutputDir $name
$zip = "$stage.zip"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Path $stage | Out-Null
$copied = 0
Get-ChildItem $PlayerDir -File | Where-Object { $_.Extension -notin @('.old', '.pdb', '.tmp') -and $_.Name -notlike '*.old' } | ForEach-Object {
    Copy-Item $_.FullName $stage; $script:copied++
}
foreach ($extra in 'PLAYER-APP.md', 'server\AC2RE-LICENSE.txt') {
    $source = Join-Path $project $extra
    if (Test-Path $source) { Copy-Item $source $stage; $copied++ }
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Output "Packaged $copied files: $zip"
Write-Output "PLAYER_PACKAGE=$zip"

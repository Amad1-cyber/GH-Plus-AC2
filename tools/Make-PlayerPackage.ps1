param(
    [string]$PlayerDir = '',    # the built player program (default: dist\player next to this folder)
    [string]$OutputDir = '',    # where the folder and the zip go (default: release\ next to this folder)
    [string]$RemasterDir = ''   # the built remastering tool (default: dist\remaster): the Player makes Remastery Grade 7 with it, on the player's PC
)
# Makes the download for players: MOD-AC2S Player alone (no server, no world, no host controls), its guide and the licence of
# the library it uses, and (0.4.90) the remastering tool beside it, which makes Remastery Grade 7 from the player's own game
# (the Player's Get Grade 7 button; the finished copy is the player's own and is never part of any download). The player's PC
# needs the .NET 10 Desktop Runtime and the 2002 game.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($PlayerDir -eq '') { $PlayerDir = Join-Path $project 'dist\player' }
if ($OutputDir -eq '') { $OutputDir = Join-Path $project 'release' }
if ($RemasterDir -eq '') { $RemasterDir = Join-Path $project 'dist\remaster' }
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
foreach ($file in 'MOD-AC2S Player.exe', 'MOD-AC2S Player.dll', 'MOD-AC2S Player.deps.json', 'MOD-AC2S Player.runtimeconfig.json',
                  'AC2RE.Definitions.dll', 'AC2RE.Utils.dll', 'MODAC2.WorldCraft.dll', 'Serilog.dll') {
    Copy-Item -LiteralPath (Join-Path $PlayerDir $file) -Destination $stage
    $copied++
}
# The tool runs from the Player's own folder (it shares the Player's AC2RE and WorldCraft libraries), so only its four own files are added.
foreach ($file in 'Remaster.exe', 'Remaster.dll', 'Remaster.deps.json', 'Remaster.runtimeconfig.json') {
    $source = Join-Path $RemasterDir $file
    if (-not (Test-Path -LiteralPath $source)) { throw "No built remastering tool in $RemasterDir ($file is missing). Run build.cmd first." }
    Copy-Item -LiteralPath $source -Destination $stage
    $copied++
}
foreach ($extra in 'PLAYER-APP.md', 'server\AC2RE-LICENSE.txt') {
    $source = Join-Path $project $extra
    if (Test-Path $source) { Copy-Item $source $stage; $copied++ }
}
# The Windows installer (0.5.4, your "create an installer for the Player also"): Install.cmd installs the Player for the user (no administrator
# rights) with Start menu and desktop shortcuts and an entry in Settings > Apps; the marker names the program for it.
foreach ($file in 'Install.cmd', 'Setup.ps1', 'Uninstall.ps1') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Install\$file") -Destination $stage; $copied++ }
[IO.File]::WriteAllText((Join-Path $stage 'player-package.json'), (@{ Product = 'MOD-AC2S-Player'; Name = 'MOD-AC2S Player';
    Manifest = 'https://www.mod-ac2.net/player-update.json'; Program = 'MOD-AC2S Player.exe' } | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
$copied++
# The patch notes (0.4.94, your "send it to the player under a box dialog ... remove this feature from the website"): the newest forty of the host's
# site\patches.json, written as patch-notes.json beside the program. The Player shows the ones a PC has not seen in its "What's new" window when a new
# version first runs, and logs them (player\PatchNotes.cs); the site no longer carries them.
$notesSource = Join-Path $project 'site\patches.json'
if (Test-Path $notesSource) {
    $invariant = [Globalization.CultureInfo]::InvariantCulture
    $culture = [Globalization.CultureInfo]::GetCultureInfo('en-US')
    $notes = @((Get-Content $notesSource -Raw -Encoding UTF8 | ConvertFrom-Json) | ForEach-Object { $_ } | Select-Object -First 40)
    $list = @($notes | ForEach-Object {
        $when = if ($_.published) { [datetimeoffset]::Parse([string]$_.published, $invariant) } else { $null }
        [ordered]@{ version = [string]$_.version; build = $(if ($_.build) { [string]$_.build } else { '' })
            date = $(if ($when) { $when.ToString('d MMM yyyy', $culture) } else { [datetime]::Parse([string]$_.date, $invariant).ToString('d MMM yyyy', $culture) })
            time = $(if ($when) { $when.ToString('HH:mm', $invariant) + ' (UTC' + $when.ToString('zzz', $invariant) + ')' } else { '' })
            kind = [string]$_.kind; goal = [string]$_.goal } })
    [IO.File]::WriteAllText((Join-Path $stage 'patch-notes.json'), (ConvertTo-Json -InputObject @($list) -Depth 3), (New-Object Text.UTF8Encoding($false)))
    $copied++
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Output "Packaged $copied files: $zip"
Write-Output "PLAYER_PACKAGE=$zip"

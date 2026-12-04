param(
    [string]$DistDir = '',      # the built program (default: dist\ next to this folder)
    [string]$OutputDir = ''     # where the folder and the zip go (default: release\ next to this folder)
)
# Makes a copy of MOD-AC2S that can be moved to another PC: the launcher, the server and the world content, and the guide,
# but none of this PC's own files (saved characters, their backups, logs, settings with this PC's network address, the
# copies set aside during a build, debug symbols). The other PC needs the .NET 10 Desktop Runtime and the 2002 game.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($DistDir -eq '') { $DistDir = Join-Path $project 'dist' }
if ($OutputDir -eq '') { $OutputDir = Join-Path $project 'release' }
$exe = Join-Path $DistDir 'MOD-AC2S.exe'
if (-not (Test-Path $exe)) { throw "No built launcher in $DistDir. Run build.cmd first." }
$version = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
$parts = $version.Split('.')
if ($parts.Count -ne 4) { throw "Unexpected launcher version '$version'." }
$server = Get-Item -LiteralPath (Join-Path $DistDir 'server\MODAC2.Server.exe')
if ($server.VersionInfo.FileVersion -ne $version) {
    throw "Launcher version $version and server version $($server.VersionInfo.FileVersion) must match."
}
$name = "MOD-AC2S-$($parts[0]).$($parts[1]).$($parts[2])-build$($parts[3])"
$stage = Join-Path $OutputDir $name
$zip = "$stage.zip"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Path $stage | Out-Null

# Copy only the shipped programs and content. The distribution tree is also the running host's working directory.
$dependencies = 'AC2RE.Definitions.dll', 'AC2RE.Utils.dll', 'MODAC2.WorldCraft.dll', 'Serilog.dll'
$programs = @{
    '' = @('MOD-AC2S.exe', 'MOD-AC2S.dll', 'MOD-AC2S.deps.json', 'MOD-AC2S.runtimeconfig.json', 'MODAC2.WorldCraft.dll')
    'server' = @('MODAC2.Server.exe', 'MODAC2.Server.dll', 'MODAC2.Server.deps.json', 'MODAC2.Server.runtimeconfig.json', 'AC2RE-LICENSE.txt', 'PYREALIUM-LICENSE.txt') + $dependencies
    'server\content' = @('world.json', 'events.json', 'npc-life.json', 'dungeons.json', 'combat.json', 'glyphs.json', 'updates.json', 'pvp.json', 'couriers.json', 'incursions.json', 'consumables.json', 'creature-roles.json', 'shards.json', 'lifestones.json', 'holy-arms.json', 'removed-props.json', 'dungeon-restore.json', 'retail-restored.json', 'quest-places.json', 'wiki-quests.json', 'wiki-places.json', 'kingdoms.json', 'start-area.json')
}
if (Test-Path -LiteralPath (Join-Path $DistDir 'remaster\Remaster.exe') -PathType Leaf) {
    $programs['remaster'] = @('Remaster.exe', 'Remaster.dll', 'Remaster.deps.json', 'Remaster.runtimeconfig.json', 'README.md', 'AC2RE-LICENSE.txt') + $dependencies
}
# MOD-AC2 World Craft (0.5.4), the 3D world editor the launcher opens.
if (Test-Path -LiteralPath (Join-Path $DistDir 'worldcraft\MOD-AC2 World Craft.exe') -PathType Leaf) {
    $programs['worldcraft'] = @('MOD-AC2 World Craft.exe', 'MOD-AC2 World Craft.dll', 'MOD-AC2 World Craft.deps.json', 'MOD-AC2 World Craft.runtimeconfig.json') + $dependencies
}
# An authored World Craft document is part of the world. Its runtime cache and backups stay on the host.
if (Test-Path -LiteralPath (Join-Path $DistDir 'server\content\world-craft.json') -PathType Leaf) {
    $programs['server\content'] += 'world-craft.json'
}
$copied = 0
foreach ($folder in $programs.Keys) {
    $source = Join-Path $DistDir $folder
    $target = Join-Path $stage $folder
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    foreach ($file in $programs[$folder]) {
        Copy-Item -LiteralPath (Join-Path $source $file) -Destination $target
        $copied++
    }
}
foreach ($doc in 'PLAYER-GUIDE.md', 'README.md', 'DEVELOPMENT-CHECKLIST.md', 'WORLD-EDITOR.md', '1.0.00-CHECKLIST.md', 'DUNGEON-CHECKLIST.md', 'FEATURE-CHECKLIST.md', 'ROADMAP-1.0.md', 'MAINTENANCE.md') {
    $source = Join-Path $project $doc
    if (Test-Path $source) { Copy-Item $source $stage; $copied++ }
}
# Networking grade 3: the firewall rules for players on the host's own network (MAINTENANCE.md, "Players on your own network").
$lan = Join-Path $PSScriptRoot 'Allow-LanPlay.ps1'
if (Test-Path $lan) { Copy-Item $lan $stage; $copied++ }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Output "Packaged $copied files: $zip"
Write-Output "PACKAGE=$zip"

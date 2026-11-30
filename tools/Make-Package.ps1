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
$parts = (Get-Item $exe).VersionInfo.FileVersion.Split('.')
if ($parts.Count -ne 4) { throw "Unexpected launcher version '$((Get-Item $exe).VersionInfo.FileVersion)'." }
$name = "MOD-AC2S-$($parts[0]).$($parts[1]).$($parts[2])-build$($parts[3])"
$stage = Join-Path $OutputDir $name
$zip = "$stage.zip"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Path $stage | Out-Null

# This PC's own files, never packaged: settings, saved characters, the online world's passwords, its admins (on another PC
# they would make an account an admin there before anyone has set its password) and its bans.
$personal = @('settings.json', 'characters.json', 'characters.json.tmp', 'accounts.json', 'admins.json', 'bans.json', 'accounts.json.lock', 'world-objectives.json', 'world-objectives.json.tmp', 'teleporters.json', 'teleporters.json.tmp')
$root = (Resolve-Path $DistDir).Path.TrimEnd('\')
$copied = 0
Get-ChildItem $root -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($root.Length + 1)
    $skip = $personal -contains $_.Name -or
            $_.Name -like 'server.log*' -or $_.Name -like 'host.log*' -or $_.Extension -in @('.old', '.pdb', '.part', '.tmp') -or
            $relative -match '(^|\\)backups(\\|$)' -or $relative -match '(^|\\)snapshots(\\|$)' -or
            $relative -match '(^|\\)(editor-runtime|craft-backups)(\\|$)' -or
            $relative -match '^player\\'  # MOD-AC2S Player has its own package (tools\Make-PlayerPackage.ps1)
    if (-not $skip) {
        $target = Join-Path $stage $relative
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item $_.FullName $target
        $script:copied++
    }
}
foreach ($doc in 'PLAYER-GUIDE.md', 'README.md', 'DEVELOPMENT-CHECKLIST.md', 'WORLD-EDITOR.md', '1.0.00-CHECKLIST.md', 'FEATURE-CHECKLIST.md', 'ROADMAP-1.0.md', 'MAINTENANCE.md') {
    $source = Join-Path $project $doc
    if (Test-Path $source) { Copy-Item $source $stage; $copied++ }
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Output "Packaged $copied files: $zip"
Write-Output "PACKAGE=$zip"

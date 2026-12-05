param([string]$ToolDir = '', [string]$OutputDir = '')
# MOD-AC2 World Craft 1's download (0.5.4): release\MOD-AC2-World-Craft-<version>-build<N>.zip from dist\world-craft (tools\Build-WorldCraft.ps1):
# the editor, the open server engine it reads worlds with, its README and the corresponding source. Never Mod-AC2's Kingsland password.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$project = Split-Path -Parent $PSScriptRoot
if (-not $ToolDir) { $ToolDir = Join-Path $project 'dist\world-craft' }
if (-not $OutputDir) { $OutputDir = Join-Path $project 'release' }

$editor = Get-Item -LiteralPath (Join-Path $ToolDir 'worldcraft\MOD-AC2 World Craft.exe')
$engine = Get-Item -LiteralPath (Join-Path $ToolDir 'server\MODAC2.Server.exe')
$parts = $editor.VersionInfo.FileVersion.Split('.')
if ($parts.Count -ne 4 -or $editor.VersionInfo.FileVersion -ne $engine.VersionInfo.FileVersion) { throw 'The editor and engine versions do not match.' }
$version = $parts[0..2] -join '.'
$build = $parts[3]
$versionSource = [IO.File]::ReadAllText((Join-Path $project 'src\MODAC2.csproj'))
if ($versionSource -notmatch "<VersionPrefix>$([regex]::Escape($version))</VersionPrefix>" -or
    ([IO.File]::ReadAllText((Join-Path $project 'build.number'))).Trim() -ne $build) {
    throw 'Build World Craft (tools\Build-WorldCraft.ps1) before packaging so the binaries and the supplied source version match.'
}

$package = [ordered]@{}
function Add-PackageFile([string]$root, [string]$relative, [string]$prefix = '') {
    $file = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing package file: $relative" }
    $package[$prefix + $relative.Replace('\', '/')] = (Get-Item -LiteralPath $file).FullName
}

# The programs and the world content the engine needs; no saves, logs, debug symbols or game data.
$files = @(
    'README.md',
    'worldcraft\MOD-AC2 World Craft.exe', 'worldcraft\MOD-AC2 World Craft.dll', 'worldcraft\MOD-AC2 World Craft.deps.json',
    'worldcraft\MOD-AC2 World Craft.runtimeconfig.json', 'worldcraft\MODAC2.WorldCraft.dll', 'worldcraft\AC2RE.Definitions.dll',
    'worldcraft\AC2RE.Utils.dll', 'worldcraft\Serilog.dll',
    'server\MODAC2.Server.exe', 'server\MODAC2.Server.dll', 'server\MODAC2.Server.deps.json', 'server\MODAC2.Server.runtimeconfig.json',
    'server\AC2RE.Definitions.dll', 'server\AC2RE.Utils.dll', 'server\MODAC2.WorldCraft.dll', 'server\Serilog.dll',
    'server\AC2RE-LICENSE.txt', 'server\PYREALIUM-LICENSE.txt'
)
$content = @(([xml][IO.File]::ReadAllText((Join-Path $project 'server\MODAC2.Server.csproj'))).Project.ItemGroup.None | ForEach-Object { $_.Update } |
    Where-Object { $_ -match '^content\\[a-z0-9-]+\.json$' } | ForEach-Object { "server\$_" } | Sort-Object -Unique)
if ($content.Count -eq 0) { throw 'No server content files were found in the project manifest.' }
foreach ($file in ($files + $content)) { Add-PackageFile $ToolDir $file }
# The marker that makes this copy update itself from the site (tools\AppUpdater.cs): only this download carries it.
$markerFolder = Join-Path ([IO.Path]::GetTempPath()) ('modac2-craft-marker-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $markerFolder
[IO.File]::WriteAllText((Join-Path $markerFolder 'world-craft-package.json'), (@{ Product = 'MOD-AC2-World-Craft'; Name = 'MOD-AC2 World Craft 1';
    Manifest = 'https://www.mod-ac2.net/world-craft-update.json'; Program = 'worldcraft\MOD-AC2 World Craft.exe' } | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
Add-PackageFile $markerFolder 'world-craft-package.json'
# The Windows installer (0.5.4): Install.cmd installs for the user with shortcuts and an entry in Settings > Apps.
foreach ($file in 'Install.cmd', 'Setup.ps1', 'Uninstall.ps1') { Add-PackageFile (Join-Path $PSScriptRoot 'Install') $file }

# Corresponding source for this build: the editor, the engine and the shared world document, with what they compile from.
$ac2re = 'third_party\ac2re\src\AC2RE-master'
$sourceFiles = @(
    'Directory.Build.props', 'build.number', 'src\MODAC2.csproj', 'src\Assets\modac2.ico', 'src\Assets\world-craft.ico', 'src\EditorPinCheck.cs',
    'tools\Build-WorldCraft.ps1', 'tools\WorldCraft\WorldCraft.csproj', 'tools\WorldCraft\README.md', 'tools\AppUpdater.cs', 'tools\DesktopShortcut.cs', 'tools\TexturePixels.cs',
    'tools\Remaster\NativeDatWriter.cs', 'tools\ServerTool\WanCheck.cs', 'tools\ServerTool\WorldProfile.cs', 'player\OnlineStatus.cs',
    'ui\BeginnersManualText.cs', 'server\MODAC2.Server.csproj', 'server\AC2RE-LICENSE.txt', 'server\PYREALIUM-LICENSE.txt',
    'shared\MODAC2.WorldCraft.csproj', "$ac2re\LICENSE.txt", "$ac2re\src\Directory.Build.props",
    "$ac2re\src\AC2RE.Definitions\AC2RE.Definitions.csproj", "$ac2re\src\AC2RE.Utils\AC2RE.Utils.csproj"
)
foreach ($file in $sourceFiles) { Add-PackageFile $project $file 'source/' }
foreach ($file in $content) { Add-PackageFile $ToolDir $file 'source/' }
foreach ($tree in 'server', 'shared', 'tools\WorldCraft', "$ac2re\src\AC2RE.Definitions", "$ac2re\src\AC2RE.Utils") {
    Get-ChildItem -LiteralPath (Join-Path $project $tree) -Recurse -File | Where-Object { $_.Extension -in '.cs', '.xaml' } | ForEach-Object {
        $relative = $_.FullName.Substring($project.Length + 1)
        if ($relative -notmatch '\\(obj|bin|build|tests|artifacts)\\') { Add-PackageFile $project $relative 'source/' }
    }
}

# Nothing private: no user folder, mail address, key or token, and none of Mod-AC2's Kingsland password file or its strings (as text or as
# .NET keeps a string in a program).
$privatePatterns = '(?i)C:\\Users\\(?!Public\\|<|%|\{|\$)[A-Za-z0-9._-]+|\b[A-Z0-9._%+-]+@(gmail|icloud|outlook|hotmail|yahoo|proton|live|me)\.[a-z]{2,}\b|-----BEGIN [A-Z ]*(PRIVATE KEY|ARGO TUNNEL TOKEN|CERTIFICATE)-----|\b(eyJ[A-Za-z0-9_-]{30,}\.[A-Za-z0-9_-]{10,}|gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,})\b|"TunnelSecret"\s*:'
foreach ($entry in $package.Keys) {
    if ([IO.Path]::GetExtension($entry) -ne '.ico' -and [IO.File]::ReadAllText($package[$entry]) -match $privatePatterns) {
        throw "A private path or credential pattern was found in $entry."
    }
}
if ($package.Keys | Where-Object { $_ -match '(?i)EditorPin\.cs$' }) { throw 'The package must not carry src\EditorPin.cs.' }
$pinFile = Join-Path $project 'src\EditorPin.cs'
if (Test-Path -LiteralPath $pinFile) {
    $latin = [Text.Encoding]::GetEncoding(28591)
    $secrets = @([regex]::Matches([IO.File]::ReadAllText($pinFile), '"([A-Za-z0-9+/=]{16,})"') | ForEach-Object { $_.Groups[1].Value })
    if ($secrets.Count -eq 0) { throw 'src\EditorPin.cs holds no string to check the package against.' }
    $needles = foreach ($secret in $secrets) { $latin.GetString([Text.Encoding]::UTF8.GetBytes($secret)); $latin.GetString([Text.Encoding]::Unicode.GetBytes($secret)) }
    foreach ($entry in $package.Keys) {
        $text = $latin.GetString([IO.File]::ReadAllBytes($package[$entry]))
        foreach ($needle in $needles) {
            if ($text.IndexOf($needle, [StringComparison]::Ordinal) -ge 0) { throw "Mod-AC2's Kingsland password data was found in $entry." }
        }
    }
}

$name = "MOD-AC2-World-Craft-$version-build$build.zip"
$null = New-Item -ItemType Directory -Path $OutputDir -Force
$zip = Join-Path $OutputDir $name
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$temp = "$zip.$([Guid]::NewGuid().ToString('N')).part"
try {
    $archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
    try { foreach ($entry in $package.Keys) { $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $package[$entry], $entry) } }
    finally { $archive.Dispose() }
    # (Move-Item, not File.Replace: Windows PowerShell passes $null as an empty backup name, which Replace refuses.)
    if (Test-Path -LiteralPath $zip) { Move-Item -LiteralPath $temp -Destination $zip -Force } else { [IO.File]::Move($temp, $zip) }
}
finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force } }
"Packaged $name with $($package.Count) files"
Get-FileHash -LiteralPath $zip -Algorithm SHA256

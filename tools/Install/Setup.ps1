param(
    # Install without questions and without starting the program afterwards (for scripted installs and the tests).
    [switch]$Quiet
)
# Installs a MOD-AC2 program from its extracted ZIP (0.5.4: your "add installation to server tool and world craft 1 to the zip and let it
# work with their Windows OS"): for the signed-in Windows user, into %LOCALAPPDATA%\Programs\<name> (no administrator rights; the program can
# update itself there), with its downloaded-file marks cleared, Start menu and desktop shortcuts, and an entry in Settings > Apps > Installed
# apps whose Uninstall removes it again. The package's marker (*-package.json) names the program.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
function Say([string]$text) { Write-Host $text }

$marker = Get-ChildItem -LiteralPath $here -Filter '*-package.json' -File | Select-Object -First 1
if (-not $marker) { throw 'This folder holds no package marker (*-package.json). Extract the whole ZIP, then run Install.cmd from it.' }
$info = Get-Content -LiteralPath $marker.FullName -Raw | ConvertFrom-Json
$name = [string]$info.Name; $product = [string]$info.Product; $program = [string]$info.Program
if ($name -notmatch '^[A-Za-z0-9 .\-]{3,60}$' -or $product -notmatch '^[A-Za-z0-9\-]{3,60}$' -or $program -match '\.\.' -or [IO.Path]::IsPathRooted($program)) {
    throw 'The package marker is not one this installer knows.'
}
if (-not (Test-Path -LiteralPath (Join-Path $here $program) -PathType Leaf)) { throw "The package holds no $program. Extract the whole ZIP first." }

# Windows: 64-bit Windows 10 or 11.
if (-not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Version.Major -lt 10) { throw "$name needs 64-bit Windows 10 or 11." }

# The .NET 10 Desktop Runtime (x64), which the program runs on.
$runtimes = @(Get-ChildItem -LiteralPath (Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App') -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -like '10.*' })
if ($runtimes.Count -eq 0) {
    Say "$name needs Microsoft's .NET 10 Desktop Runtime (x64), which this PC does not have yet."
    if (-not $Quiet -and (Read-Host "Open Microsoft's download page now? (Y/N)") -match '^[Yy]') { Start-Process 'https://dotnet.microsoft.com/download/dotnet/10.0' }
    Say 'Install ".NET Desktop Runtime 10" for Windows x64 from that page, then run Install.cmd again.'
    exit 1
}

$target = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $target $program
# An installed copy that is running must close first (its files are replaced).
$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) { throw "$name is running from $target. Close it, then run Install.cmd again." }

Say "Installing $name $((Get-Item -LiteralPath (Join-Path $here $program)).VersionInfo.FileVersion) into $target ..."
New-Item -ItemType Directory -Force -Path $target | Out-Null
# The programs and their files; the source in the ZIP stays where it was extracted.
$sourceRoot = (Resolve-Path -LiteralPath $here).Path.TrimEnd('\')
Get-ChildItem -LiteralPath $sourceRoot -Recurse -File | Where-Object { $_.FullName.Substring($sourceRoot.Length + 1) -notmatch '^source\\' } | ForEach-Object {
    $relative = $_.FullName.Substring($sourceRoot.Length + 1)
    $destination = Join-Path $target $relative
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
}
# Files from the internet carry a mark that makes Windows warn on every start: the installed copy is cleared of it.
Get-ChildItem -LiteralPath $target -Recurse -File | Unblock-File

# Shortcuts: the Start menu (in a MOD-AC2 folder) and the desktop.
$shell = New-Object -ComObject WScript.Shell
function Shortcut([string]$path) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
    $link = $shell.CreateShortcut($path)
    $link.TargetPath = $exe; $link.WorkingDirectory = Split-Path -Parent $exe; $link.IconLocation = "$exe,0"
    $link.Description = "$name for Asheron's Call 2: Fallen Kings"; $link.Save()
}
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) "MOD-AC2\$name.lnk"
$desktopFolder = if ($env:MOD_AC2S_DESKTOP) { $env:MOD_AC2S_DESKTOP } else { [Environment]::GetFolderPath('DesktopDirectory') }
$desktop = Join-Path $desktopFolder "$name.lnk"
Shortcut $startMenu
Shortcut $desktop
# The program's own shortcut keeper (tools\DesktopShortcut.cs) knows this one is made.
$memory = Join-Path $env:LOCALAPPDATA "$product\shortcut.txt"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $memory) | Out-Null
[IO.File]::WriteAllText($memory, $exe)

# Settings > Apps > Installed apps: its name, version, publisher, size, and Uninstall.
$key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$product"
New-Item -Path $key -Force | Out-Null
$size = [int]((Get-ChildItem -LiteralPath $target -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
$values = [ordered]@{
    DisplayName = $name; DisplayVersion = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion; Publisher = 'Mod-AC2 (www.mod-ac2.net)'
    DisplayIcon = "$exe,0"; InstallLocation = $target; URLInfoAbout = 'https://www.mod-ac2.net/'; InstallDate = (Get-Date -Format 'yyyyMMdd')
    UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $target 'Uninstall.ps1')`""
}
foreach ($v in $values.GetEnumerator()) { Set-ItemProperty -Path $key -Name $v.Key -Value $v.Value }
Set-ItemProperty -Path $key -Name EstimatedSize -Value $size -Type DWord
Set-ItemProperty -Path $key -Name NoModify -Value 1 -Type DWord
Set-ItemProperty -Path $key -Name NoRepair -Value 1 -Type DWord

Say "$name is installed: Start menu > MOD-AC2 > $name, and on the desktop. It updates itself from www.mod-ac2.net; remove it in Settings > Apps > Installed apps."
if (-not $Quiet) { Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) }

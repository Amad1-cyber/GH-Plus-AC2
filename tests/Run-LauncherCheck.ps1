param(
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$CandidateDirectory = ''
)
# The launcher must carry its name and build count, and its window must draw at any size without error
# (a window squeezed too short once crashed the painting code). Pictures are drawn off-screen with --snapshot.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$project = Split-Path -Parent $PSScriptRoot
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { Write-Output "PASS  $what" } else { Write-Output "FAIL  $what"; $script:failed++ } }

$OutputDir = [IO.Path]::GetFullPath($OutputDir)
if ($CandidateDirectory) {
    $programDir = (Resolve-Path -LiteralPath $CandidateDirectory).Path
    $server = Get-Item -LiteralPath (Join-Path $programDir 'server\MODAC2.Server.exe')
    $expectedVersion = $server.VersionInfo.FileVersion
} else {
    & dotnet build (Join-Path $project 'src\MODAC2.csproj') -c Release -o $OutputDir --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
    $programDir = $OutputDir
}

$exe = Join-Path $programDir 'MOD-AC2S.exe'
Check (Test-Path $exe) 'the launcher program is MOD-AC2S.exe'
$info = (Get-Item $exe).VersionInfo
Check ($info.ProductName -eq 'MOD-AC2S') "the product name is MOD-AC2S ('$($info.ProductName)')"
if ($CandidateDirectory) {
    Check ($info.FileVersion -eq $expectedVersion) "the launcher and candidate server carry the same version and build ($expectedVersion)"
} else {
    $build = (Get-Content (Join-Path $project 'build.number')).Trim()
    Check ($info.FileVersion -match "^\d+\.\d+\.\d+\.$build$") "the file version carries the build count $build ($($info.FileVersion))"
}
Check (-not (Test-Path (Join-Path $programDir 'MODAC2.exe'))) 'no leftover MODAC2.exe beside it'

$pictures = Join-Path $OutputDir 'snapshots'
New-Item -ItemType Directory -Force $pictures | Out-Null
$cases = @(
    @{ Name = 'normal';    Extra = @() },
    @{ Name = 'activity';  Extra = @('--activity') },
    @{ Name = 'settings';  Extra = @('--settings') },
    @{ Name = 'details';   Extra = @('--settings', '--activity') },
    @{ Name = 'host-controls'; Extra = @('--host-controls') },
    @{ Name = 'squeezed';  Extra = @('--settings', '--height', '300') },
    @{ Name = 'flat';      Extra = @('--height', '40') },
    # The connection's progress inside the main window, in the artwork's place (0.4.44 build 66: no separate window).
    @{ Name = 'connecting'; Extra = @('--connecting') },
    @{ Name = 'connecting-squeezed'; Extra = @('--connecting', '--height', '300') }
)
foreach ($case in $cases) {
    $png = Join-Path $pictures "$($case.Name).png"
    $process = Start-Process -FilePath $exe -ArgumentList (@('--snapshot', "`"$png`"") + $case.Extra) -WindowStyle Hidden -PassThru -Wait
    $drawn = (Test-Path $png) -and ((Get-Item $png).Length -gt 5000)
    Check ($process.ExitCode -eq 0 -and $drawn) "the window draws without error: $($case.Name)"
}
# The desktop shortcut's own name carries the version and build, and an update replaces this program's older shortcuts
# only. The desktop is a temporary folder here (MOD_AC2S_DESKTOP), never the real one.
$parts = $info.FileVersion.Split('.')
$versionNumber = $parts[0..2] -join '.'
$expectedName = "MOD-AC2S Version $versionNumber and BUILD $($parts[3]).lnk"
$desktop = Join-Path $OutputDir 'desktop'
New-Item -ItemType Directory -Force $desktop | Out-Null
$env:MOD_AC2S_DESKTOP = $desktop
try {
    $shell = New-Object -ComObject WScript.Shell
    function New-Link([string]$name, [string]$target) {
        $link = $shell.CreateShortcut((Join-Path $desktop $name)); $link.TargetPath = $target; $link.Save()
    }
    function Get-Links { @(Get-ChildItem $desktop -Filter *.lnk | ForEach-Object { $_.Name }) }

    # With no shortcut there, an update makes none.
    Start-Process -FilePath $exe -ArgumentList '--update-shortcut' -WindowStyle Hidden -Wait
    Check ((Get-Links).Count -eq 0) 'updating with no desktop shortcut creates none'

    # Two older shortcuts of this program, and one that only shares the start of the name.
    New-Link 'MOD-AC2S.lnk' $exe
    New-Link 'MOD-AC2S Version 0.0.1 and BUILD 1.lnk' $exe
    New-Link 'MOD-AC2S notes.lnk' "$env:WINDIR\notepad.exe"
    Start-Process -FilePath $exe -ArgumentList '--update-shortcut' -WindowStyle Hidden -Wait
    $links = Get-Links
    Check ($links -contains $expectedName) "the shortcut is named for this version and build: $expectedName"
    Check (-not ($links -contains 'MOD-AC2S.lnk') -and -not ($links -contains 'MOD-AC2S Version 0.0.1 and BUILD 1.lnk')) 'the older shortcuts of this program are gone'
    Check ($links -contains 'MOD-AC2S notes.lnk') 'a shortcut that only shares the start of the name is left alone'
    $made = $shell.CreateShortcut((Join-Path $desktop $expectedName))
    Check ($made.TargetPath -ieq $exe -and $made.Arguments -eq '--play' -and $made.IconLocation -like "$exe*") 'it starts this program with --play and uses its icon'

    # Making one from scratch works too.
    Remove-Item "$desktop\*.lnk" -Force
    Start-Process -FilePath $exe -ArgumentList '--make-shortcut' -WindowStyle Hidden -Wait
    Check ((Get-Links) -contains $expectedName -and (Get-Links).Count -eq 1) 'making a shortcut creates exactly the one named for this version and build'
} finally {
    Remove-Item Env:MOD_AC2S_DESKTOP -ErrorAction SilentlyContinue
}

& dotnet run --project (Join-Path $PSScriptRoot 'LauncherLogTests\LauncherLogTests.csproj') -c Release "-p:BuildNumber=$($parts[3])"
if ($LASTEXITCODE -ne 0) { throw 'Launcher Activity timestamp checks failed.' }
if ($failed -gt 0) { throw "$failed launcher check(s) failed." }
Write-Output 'ALL PASSED'

param(
    [Parameter(Mandatory)][string]$PlayerDir,   # the built player program (dist\player)
    [Parameter(Mandatory)][string]$WorkDir
)
# The players' download: made by tools\Make-PlayerPackage.ps1 from the built player program, it must hold the player program, its
# guide and its library's licence, and nothing of the host's (no server, no world, no saved characters, no settings); unpacked,
# the program runs.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$PlayerDir = [IO.Path]::GetFullPath($PlayerDir)
$WorkDir = [IO.Path]::GetFullPath($WorkDir)
$project = Split-Path -Parent $PSScriptRoot
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { Write-Output "PASS  $what" } else { Write-Output "FAIL  $what"; $script:failed++ } }
New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null
$fake = Join-Path $WorkDir ('player-dist-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fake | Out-Null
Copy-Item (Join-Path $PlayerDir '*') $fake -Recurse
Set-Content (Join-Path $fake 'accounts.json') '{"private":"test account"}'
Set-Content (Join-Path $fake 'local-export.zip') 'private export'
Set-Content (Join-Path $fake 'unexpected.dll') 'unrelated runtime dependency'
Set-Content (Join-Path $fake 'portal.dat') 'locally generated game archive'
$made = & (Join-Path $project 'tools\Make-PlayerPackage.ps1') -PlayerDir $fake -OutputDir $WorkDir
$zip = ($made | Where-Object { $_ -like 'PLAYER_PACKAGE=*' } | Select-Object -First 1) -replace '^PLAYER_PACKAGE=', ''
$version = (Get-Item (Join-Path $PlayerDir 'MOD-AC2S Player.exe')).VersionInfo.FileVersion.Split('.')
Check ((Test-Path $zip) -and (Split-Path -Leaf $zip) -eq "MOD-AC2S-Player-$($version[0]).$($version[1]).$($version[2])-build$($version[3]).zip") "the players' download is made: $(Split-Path -Leaf $zip)"
$unpacked = Join-Path $WorkDir 'unpacked'
if (Test-Path $unpacked) { Remove-Item $unpacked -Recurse -Force }
Expand-Archive $zip $unpacked
$files = @(Get-ChildItem $unpacked -Recurse -File | ForEach-Object { $_.FullName.Substring($unpacked.Length + 1) })
Check ($files -contains 'MOD-AC2S Player.exe' -and $files -contains 'PLAYER-APP.md' -and $files -contains 'AC2RE-LICENSE.txt') 'it holds the player program, its guide and the licence of the library it uses'
# 0.4.90: the remastering tool beside the Player (its Get Grade 7 button makes Remastery Grade 7 from the player's own game with it);
# it shares the Player's AC2RE and WorldCraft libraries, so only its four own files are added, and no game file is ever in the package.
Check (($files -contains 'Remaster.exe') -and ($files -contains 'Remaster.dll') -and ($files -contains 'Remaster.deps.json') -and ($files -contains 'Remaster.runtimeconfig.json')) 'it holds the remastering tool the Get Grade 7 button runs'
$gameFiles = @($files | Where-Object { $_ -match '(?i)\.dat$|ac2client|d3d[89]\.dll$|reshade|\.fx$|\.fxh$' })
Check ($gameFiles.Count -eq 0) "it holds no game file and no graphics layer file (those come from the player's own game and from the site's layer pack: $($gameFiles -join ', '))"
$host_ = @($files | Where-Object { $_ -match '(?i)MODAC2\.Server|MOD-AC2S\.exe$|world\.json|characters\.json|settings\.json|accounts\.json|\.pdb$|\.old$|server\.log' })
Check ($host_.Count -eq 0) "it holds no server, no world and nothing of the host's ($($host_ -join ', '))"
$unexpected = @($files | Where-Object { $_ -match 'local-export\.zip$|unexpected\.dll$|portal\.dat$' })
Check ($unexpected.Count -eq 0) "unshipped exports, dependencies and game archives stay local ($($unexpected -join ', '))"
# The compiler writes each program's symbol-file path into it; a folder under C:\Users\ would name the builder's Windows user.
$named = @(Get-ChildItem $unpacked -Recurse -File -Include *.dll, *.exe | Where-Object { [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($_.FullName)) -match '(?i)[A-Z]:\\Users\\(?!Public\\)' } | ForEach-Object { $_.Name })
Check ($named.Count -eq 0) "no program in it names a folder of the PC it was built on ($($named -join ', '))"
# Unpacked, the program runs: its own checks, then an unreachable world that it must report and not hang on.
$report = Join-Path $WorkDir 'selftest.txt'
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = Join-Path $unpacked 'MOD-AC2S Player.exe'; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
$info.Arguments = "--selftest --data `"$(Join-Path $WorkDir 'profile')`" --link wss://127.0.0.1:9/b#AbCdEfGhIjKlMnOpQrStUv --account packagecheck --password Kingsland2026 --pin 2580 --port 29700 --expect-refusal --report `"$report`""
$p = [Diagnostics.Process]::Start($info)
if (-not $p.WaitForExit(60000)) { Stop-Process -Id $p.Id -Force }
$lines = if (Test-Path $report) { @(Get-Content $report) } else { @() }
Check ($p.ExitCode -eq 0 -and $lines -contains 'ALL PASSED') "the unpacked player program runs its checks and reports an unreachable world ($(@($lines -match 'refuses') -join ''))"
# The tool runs from the unpacked package, as it will on the player's PC (its libraries are the Player's): its own checks pass there.
$tool = New-Object Diagnostics.ProcessStartInfo
$tool.FileName = Join-Path $unpacked 'Remaster.exe'; $tool.Arguments = 'self-test'; $tool.UseShellExecute = $false; $tool.CreateNoWindow = $true
$tool.RedirectStandardOutput = $true; $tool.RedirectStandardError = $true
$t = [Diagnostics.Process]::Start($tool)
$toolOut = $t.StandardOutput.ReadToEndAsync(); $toolErr = $t.StandardError.ReadToEndAsync()
if (-not $t.WaitForExit(180000)) { Stop-Process -Id $t.Id -Force }
Check ($t.ExitCode -eq 0) "the remastering tool runs its own checks from the unpacked package ($((($toolErr.Result + $toolOut.Result) -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last 1)))"
# Its window draws off-screen, also with the connection's progress over the play page (0.4.44 build 66: no separate window).
foreach ($case in @(@{ Name = 'window'; Extra = '' }, @{ Name = 'window-connecting'; Extra = ' --connecting' })) {
    $png = Join-Path $WorkDir "player-$($case.Name).png"
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $unpacked 'MOD-AC2S Player.exe'; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.Arguments = "--snapshot `"$png`" `"$(Join-Path $WorkDir 'profile')`"$($case.Extra)"
    $p = [Diagnostics.Process]::Start($info)
    if (-not $p.WaitForExit(60000)) { Stop-Process -Id $p.Id -Force }
    Check ($p.ExitCode -eq 0 -and (Test-Path $png) -and (Get-Item $png).Length -gt 5000) "the player window draws without error: $($case.Name)"
}
Write-Output ($(if ($failed -eq 0) { 'ALL PLAYER PACKAGE CHECKS PASSED' } else { "$failed FAILED" }))
exit $failed

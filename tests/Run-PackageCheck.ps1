param(
    [Parameter(Mandatory)][string]$DistDir,      # a built dist folder (the test copies it and adds personal files to the copy)
    [Parameter(Mandatory)][string]$WorkDir,      # scratch folder
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29270
)
# The package for another PC must hold the program and nothing of this PC's own, and it must run from wherever it is unpacked.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$DistDir = [IO.Path]::GetFullPath($DistDir)
$WorkDir = [IO.Path]::GetFullPath($WorkDir)
$project = Split-Path -Parent $PSScriptRoot
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { Write-Output "PASS  $what" } else { Write-Output "FAIL  $what"; $script:failed++ } }

$fake = Join-Path $WorkDir 'dist'
if (Test-Path $WorkDir) { Remove-Item $WorkDir -Recurse -Force }
New-Item -ItemType Directory -Path $fake | Out-Null
Copy-Item (Join-Path $DistDir '*') $fake -Recurse
# This PC's own files, as a real dist folder has them after playing.
Set-Content (Join-Path $fake 'settings.json') '{"AdapterIp":"10.0.0.99","Account":"someone"}'
Set-Content (Join-Path $fake 'server\characters.json') '[{"Name":"Private"}]'
Set-Content (Join-Path $fake 'server\server.log') 'a log'
Set-Content (Join-Path $fake 'server\server.log.old') 'an old log'
Set-Content (Join-Path $fake 'host.log') 'privateaccount background hosting log'
Set-Content (Join-Path $fake 'host.log.old') 'privateaccount previous hosting log'
New-Item -ItemType Directory -Force (Join-Path $fake 'server\backups') | Out-Null
Set-Content (Join-Path $fake 'server\backups\characters-20261127-220000.json') '[{"Name":"Private"}]'
Set-Content (Join-Path $fake 'MOD-AC2S.exe.old') 'set aside'
# The online world's passwords, admins and bans (an admin list on another PC would make that account an admin there).
Set-Content (Join-Path $fake 'server\accounts.json') '{"privateaccount":{"Salt":"c2FsdA=="}}'
Set-Content (Join-Path $fake 'server\admins.json') '["PrivateAdmin"]'
Set-Content (Join-Path $fake 'server\bans.json') '{"privatepest":{"Reason":"spam"}}'
# The world's shared objectives (0.4.52): this world's own progress, not the program.
Set-Content (Join-Path $fake 'server\world-objectives.json') '{"The Beetle Tide":{"Count":7,"LastBlow":"PrivateHunter"}}'
# Who may teleport (0.4.54): the host's own account and character.
Set-Content (Join-Path $fake 'server\teleporters.json') '["privatehost/PrivateTraveller"]'
# The note a shutdown ordered in VS Code leaves (0.4.55): this PC's own state.
Set-Content (Join-Path $fake 'host-stopped.json') '{"Stopped":"2026-11-29T22:00:00","By":"PrivateStopper"}'
New-Item -ItemType Directory -Force -Path (Join-Path $fake 'server\editor-runtime'), (Join-Path $fake 'server\content\craft-backups') | Out-Null
Set-Content (Join-Path $fake 'server\editor-runtime\players.json') '[{"Name":"PrivateEditorPlayer"}]'
Set-Content (Join-Path $fake 'server\content\craft-backups\world-craft-private.json') '{"Private":"old authored world"}'
# Unrecognized runtime files cannot be picked up even when their names look like content or dependencies.
Set-Content (Join-Path $fake 'server\content\local-export.json') '{"Private":"private world export"}'
Set-Content (Join-Path $fake 'server\seed.zip') 'private world snapshot'
Set-Content (Join-Path $fake 'unexpected.dll') 'unrelated runtime dependency'
Set-Content (Join-Path $fake 'server\portal.dat') 'locally generated game archive'

$out = & (Join-Path $project 'tools\Make-Package.ps1') -DistDir $fake -OutputDir (Join-Path $WorkDir 'release')
$zip = ($out | Where-Object { $_ -like 'PACKAGE=*' }) -replace '^PACKAGE=', ''
Check ($zip -and (Test-Path $zip)) "a zip is made: $(Split-Path $zip -Leaf)"
$version = (Get-Item (Join-Path $DistDir 'MOD-AC2S.exe')).VersionInfo.FileVersion.Split('.')
Check ((Split-Path $zip -Leaf) -eq "MOD-AC2S-$($version[0]).$($version[1]).$($version[2])-build$($version[3]).zip") 'it is named for the version and build'

$unpacked = Join-Path $WorkDir 'other-pc'
Expand-Archive $zip $unpacked
$files = Get-ChildItem $unpacked -Recurse -File | ForEach-Object { $_.FullName.Substring($unpacked.Length + 1) }
Check ($files -contains 'MOD-AC2S.exe' -and $files -contains 'server\MODAC2.Server.exe' -and
       $files -contains 'server\content\world.json' -and $files -contains 'server\content\events.json') 'it holds the launcher, the server, the world content and the events/storyline file'
Check ($files -contains 'PLAYER-GUIDE.md' -and $files -contains 'README.md') 'it holds the player guide and the README'
Check ($files -contains 'server\AC2RE-LICENSE.txt' -and $files -contains 'server\PYREALIUM-LICENSE.txt') 'it holds the third-party licences'
$leaks = $files | Where-Object { $_ -match 'settings\.json$|characters|server\.log|host\.log|backups|editor-runtime|\.old$|\.pdb$|accounts\.json|admins\.json|bans\.json|world-objectives|teleporters|host-stopped' }
Check (@($leaks).Count -eq 0) "it holds none of this PC's files: settings, saved characters, backups, logs, set-aside copies, symbols, passwords, admins, bans ($(@($leaks) -join ', '))"
$unexpected = @($files | Where-Object { $_ -match 'local-export\.json$|seed\.zip$|unexpected\.dll$|portal\.dat$' })
Check ($unexpected.Count -eq 0) "unshipped content, exports, dependencies and game archives stay local ($($unexpected -join ', '))"
$text = Get-ChildItem $unpacked -Recurse -File -Include *.json, *.md, *.txt | ForEach-Object { Get-Content $_.FullName -Raw }
Check (-not ($text -match '10\.0\.0\.99|"Private"|privateaccount|PrivateAdmin|privatepest|PrivateHunter|PrivateTraveller|PrivateStopper')) "no personal value appears in any packaged text file"
# The compiler writes each program's symbol-file path into it; a folder under C:\Users\ would name the builder's Windows user.
$named = @(Get-ChildItem $unpacked -Recurse -File -Include *.dll, *.exe | Where-Object { [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($_.FullName)) -match '(?i)[A-Z]:\\Users\\(?!Public\\)' } | ForEach-Object { $_.Name })
Check ($named.Count -eq 0) "no program in it names a folder of the PC it was built on ($($named -join ', '))"
$hasNpcCatalog = [version]($version -join '.') -ge [version]'0.4.19.0'
if ($hasNpcCatalog) {
    $worldFile = Join-Path $unpacked 'server\content\world.json'
    $worldContent = Get-Content -LiteralPath $worldFile -Raw -Encoding UTF8 | ConvertFrom-Json
    Check ($worldContent.npcCatalog.Count -gt 0 -and $worldContent.npcPlacements.Count -gt 0 -and
           (Get-FileHash -LiteralPath $worldFile).Hash -eq (Get-FileHash -LiteralPath (Join-Path $DistDir 'server\content\world.json')).Hash) 'the complete NPC catalog and placement data are packaged byte for byte'
}
if ([version]($version -join '.') -ge [version]'0.4.25.0') {
    $glyphFile = Join-Path $unpacked 'server\content\glyphs.json'
    Check ((Test-Path -LiteralPath $glyphFile) -and
           (Get-FileHash -LiteralPath $glyphFile).Hash -eq (Get-FileHash -LiteralPath (Join-Path $DistDir 'server\content\glyphs.json')).Hash) 'the vault glyph rules and entrance locations are packaged byte for byte'
}

# It runs from where it was unpacked: the packaged server starts, reads the world, listens and stops cleanly.
$saved = [Console]::InputEncoding
try { [Console]::InputEncoding = New-Object Text.UTF8Encoding($false) } catch { }
$server = $null
try {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $unpacked 'server\MODAC2.Server.exe'
    $info.Arguments = "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`""
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $server = New-Object Diagnostics.Process; $server.StartInfo = $info
    $server.Start() | Out-Null
    $stdout = $server.StandardOutput.ReadToEndAsync(); $stderr = $server.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    do {
        Start-Sleep -Milliseconds 100
        $ready = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains ($Port + 1)
    } until ($ready -or $server.HasExited -or [DateTime]::UtcNow -gt $deadline)
    Check $ready 'the unpacked server starts and listens'
    $server.StandardInput.WriteLine('stop'); $server.StandardInput.Flush()
    Check ($server.WaitForExit(8000) -and $server.ExitCode -eq 0) 'and stops cleanly'
    Check ($stdout.Result -match "World 'Kingsland' listening" -and $stdout.Result -match 'World records read' -and
           $stdout.Result -match 'World events: raids on [1-9]\d* town\(s\).*storyline: [1-9]\d* chapter\(s\)') 'it reads Kingsland and loads the packaged raids, bosses and storyline'
    Check ($stdout.Result -match '0 saved character\(s\)') 'it starts with no saved characters of its own'
    if ($hasNpcCatalog) {
        # Every definition is placed, or (since 0.4.32) deliberately left out: an installed object with no recorded place.
        $complete = $stdout.Result -match 'NPC coverage: (?<placed>[1-9]\d*)/(?<all>[1-9]\d*) definitions placed;.*?(?<left>\d+) installed objects with no recorded place left out'
        Check ($complete -and [int]$Matches['placed'] + [int]$Matches['left'] -eq [int]$Matches['all'] -and [int]$Matches['all'] -ge $worldContent.npcCatalog.Count) "the unpacked server accounts for every NPC definition in its catalog: placed, or an installed object with no recorded place left out ($(if ($complete) { "$($Matches['placed']) placed, $($Matches['left']) left out of $($Matches['all'])" } else { 'no coverage line' }))"
    }
} finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    try { [Console]::InputEncoding = $saved } catch { }
}
if ($failed -gt 0) { throw "$failed package check(s) failed." }
Write-Output 'ALL PASSED'

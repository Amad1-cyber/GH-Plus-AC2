param(
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29240,
    [switch]$SkipLauncherCheck,
    [switch]$GameplayOnly,
    [string]$StartPhase = 'keep',
    [string[]]$OnlyPhases = @(),
    [string]$CandidateDirectory = '',
    [switch]$Headless
)
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
# The replays count on the start every character had before 0.4.69 (10 health and 25 vigor, no experience, a weapon of each
# kind, and no Beginner's Manual): their servers keep it (StartingRoll.Classic). The new start is checked by LinkTests and the real-game check.
$env:MODAC2_CLASSIC_START = '1'
$env:MODAC2_KINGSLAND_SCALE = '1'; $env:MODAC2_ATTRIBUTES = '1'; $env:MODAC2_START_AREA_OBJECTS = '1' # (the Crafting Hall and the start's forges, left out of the shipped server since 0.4.94) # the replays count on Kingsland's low-point vitals and attributes (the shipped default since 0.4.93 is the 2002 vitals, no attributes)
# The crafting checks count on a recipe making exactly what it names: their servers roll no failures or mutations (0.4.75's rolls;
# GameServer.SteadyCrafting).
$env:MODAC2_STEADY_CRAFT = '1'
$project = Split-Path -Parent $PSScriptRoot
$evidence = Join-Path ([IO.Path]::GetTempPath()) ('modac2-replay-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $evidence | Out-Null
$serverOutput = Join-Path $evidence 'server'
$playerOutput = Join-Path $evidence 'player'
$packageDist = Join-Path $project 'dist'
$candidateHashes = @{}
if ($CandidateDirectory) {
    $packageDist = (Resolve-Path -LiteralPath $CandidateDirectory).Path
    $playerOutput = Join-Path $packageDist 'player'
    $version = $null
    foreach ($program in @('MOD-AC2S.exe', 'server\MODAC2.Server.exe', 'player\MOD-AC2S Player.exe')) {
        $path = Join-Path $packageDist $program
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing candidate program: $program" }
        $actualVersion = (Get-Item -LiteralPath $path).VersionInfo.FileVersion
        if ($version -and $version -ne $actualVersion) { throw 'Candidate launcher, server and Player versions do not match.' }
        $version = $actualVersion
    }
    foreach ($program in Get-ChildItem -LiteralPath $packageDist -Recurse -File | Where-Object Extension -in '.exe', '.dll') {
        $candidateHashes[$program.FullName] = (Get-FileHash -LiteralPath $program.FullName -Algorithm SHA256).Hash
    }
    $serverSource = Join-Path $packageDist 'server'
    # The server writes its editor catalog and terrain beside the executable, even with an isolated character store.
    # Run a byte-for-byte copy so replay runs cannot change that state in the supplied build or in another replay.
    $scratchContent = Join-Path $serverOutput 'content'
    New-Item -ItemType Directory -Path $scratchContent | Out-Null
    Get-ChildItem -LiteralPath $serverSource -File | Where-Object {
        $_.Extension -in '.exe', '.dll', '.txt' -or $_.Name -like '*.deps.json' -or $_.Name -like '*.runtimeconfig.json'
    } | Copy-Item -Destination $serverOutput
    # Not the host's own World Craft document (content\world-craft.json): it is the live world's edits, not part of the candidate (5 December
    # 2026: an edit made in World Craft 1 during the run named an object the replays' fixed-date world lacks, and its warning stopped them).
    Get-ChildItem -LiteralPath (Join-Path $serverSource 'content') -Filter '*.json' -File | Where-Object { $_.Name -ne 'world-craft.json' } |
        Copy-Item -Destination $scratchContent
    $serverHash = $candidateHashes[(Join-Path $serverSource 'MODAC2.Server.exe')]
    if ((Get-FileHash -LiteralPath (Join-Path $serverOutput 'MODAC2.Server.exe') -Algorithm SHA256).Hash -ne $serverHash) {
        throw 'The isolated replay server does not match the candidate.'
    }
    Write-Output "CANDIDATE=$packageDist; VERSION=$version; SERVER_SHA256=$serverHash"
} else {
    & dotnet build (Join-Path $project 'server\MODAC2.Server.csproj') -c Release -o $serverOutput --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Server build failed.' }
}
function Confirm-CandidatePrograms {
    foreach ($path in $candidateHashes.Keys) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $candidateHashes[$path]) { throw "Candidate changed during the replay: $path" }
    }
    if ($candidateHashes.Count) { Write-Output "PASS  $($candidateHashes.Count) candidate programs retain their original SHA-256 after the replay" }
}
$worldContent = Join-Path $serverOutput 'content\world.json'
& dotnet build (Join-Path $PSScriptRoot 'ProtocolReplay\ProtocolReplay.csproj') -c Release -o "$evidence\protocol" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Replay build failed.' }
& dotnet build (Join-Path $PSScriptRoot 'GameplayReplay\GameplayReplay.csproj') -c Release -o "$evidence\gameplay" --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Gameplay replay build failed.' }
$server = $null
$phases = @('keep', 'names', 'resume', 'gameplay', 'loot-use', 'skills', 'skills-resume', 'hotbar', 'multiplayer', 'equipment', 'travel', 'species', 'visibility', 'creature', 'aggression', 'casters', 'places', 'npcs', 'npc-life', 'chat-npcs', 'dungeons', 'events', 'movement', 'penalties', 'death-corpse', 'effects', 'social', 'chat', 'society', 'kin-loot', 'live', 'quests', 'wiki', 'hovel', 'pvp', 'pvp-resume', 'dupes', 'dupes-resume', 'events-overlap', 'events-resume', 'admin', 'recall-save', 'recall-resume', 'crash', 'crash-resume')
$startIndex = [Array]::IndexOf($phases, $StartPhase)
if ($startIndex -lt 0) { throw "Unknown starting phase '$StartPhase'." }
foreach ($requested in $OnlyPhases) { if ($phases -notcontains $requested) { throw "Unknown phase '$requested'." } }
$selectedPhases = @($phases[$startIndex..($phases.Count - 1)] | Where-Object { $OnlyPhases.Count -eq 0 -or $OnlyPhases -contains $_ })
if ($selectedPhases -contains 'casters') {
    # The installed world used by replays has no huntable Gurog Warlock. In the isolated server copy only, give the placed
    # Drudge Mystic the Warlock's Flame Bolt affliction so CasterScenario exercises the live player-effect path every run.
    # This does not touch server/content or a supplied candidate package.
    $rolesPath = Join-Path $serverOutput 'content\creature-roles.json'
    $roleConfig = [IO.File]::ReadAllText($rolesPath) | ConvertFrom-Json
    $replayRole = [PSCustomObject]@{
        kind = 'replay-flame-bolt'; words = @('Drudge Mystic'); range = 18; armour = 0.5
        hit = 'casts a spell at you'; miss = "'s spell misses you"; skill = '0x60'; afflicts = '0x59'
    }
    $roleConfig.roles = @($replayRole) + @($roleConfig.roles)
    [IO.File]::WriteAllText($rolesPath, (ConvertTo-Json -InputObject $roleConfig -Depth 16), (New-Object Text.UTF8Encoding($false)))
}
# Windows PowerShell 5.1 writes a UTF-8 byte-order mark into a redirected child's stdin as soon as the child starts
# when the console is in code page 65001. The server would then read "<BOM>stop" instead of "stop" and never
# shut down, so the child gets BOM-free UTF-8 for the duration of the test.
$savedInputEncoding = [Console]::InputEncoding
try { [Console]::InputEncoding = New-Object Text.UTF8Encoding($false) } catch { }
try {
foreach ($phase in $selectedPhases) {
  $stdout = $null
  $stderr = $null
  if ($phase -eq 'names') {
    # A character saved by an older build: its item names are still the template "{{item}} ".
    $savedFile = "$evidence\characters.json"
    $saved = [IO.File]::ReadAllText($savedFile)
    # Other numeric fields (such as "CombatMode") may sit between "Equipped" and "Name", so allow for them.
    $stale = [regex]::Replace($saved, '("Equipped":\s*\d+,(?:\s*"\w+":\s*\d+,)*\s*"Name":\s*")[^"]*(")', '${1}{{item}} ${2}')
    if ($stale -eq $saved) { throw 'No saved item names were found to make stale.' }
    [IO.File]::WriteAllText($savedFile, $stale, (New-Object Text.UTF8Encoding($false)))
  }
  try {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $serverOutput 'MODAC2.Server.exe'
    # The replay clients reach creatures and NPCs by jumping straight to them, which the default movement check refuses;
    # only the 'movement' phase runs with the default (refusing), and tests it.
    $moveCheck = if ($phase -eq 'movement') { '' } else { ' --movecheck log' }
    # The live world (content/updates.json) follows the date: every phase runs on a fixed one, before the first update, so its
    # results do not change with the calendar; 'live' runs on 5 December 2026 (update 1 in force, the Double Experience Weekend on).
    # The dungeon replay also covers the Isle of Tears Dungeon restored by the first live update (5 December 2026).
    $liveNow = if ($phase -in 'live', 'quests', 'hovel', 'dungeons') { ' --live-now "2026-12-05 12:00"' } else { ' --live-now "2026-11-01 12:00"' }
    $info.Arguments = "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$evidence\characters.json`" --dev$moveCheck$liveNow"
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $server = New-Object Diagnostics.Process
    $server.StartInfo = $info
    $server.Start() | Out-Null
    $stdout = $server.StandardOutput.ReadToEndAsync()
    $stderr = $server.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(10)
    do {
        Start-Sleep -Milliseconds 100
        if ($server.HasExited) { throw "Test server exited: $($stdout.Result)" }
        $ready = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains ($Port + 1)
    } until ($ready -or [DateTime]::UtcNow -gt $deadline)
    if (-not $ready) { throw 'Test server did not start in time.' }
    if ($phase -in @('names', 'gameplay', 'loot-use', 'skills', 'skills-resume', 'hotbar', 'multiplayer', 'equipment', 'travel', 'species', 'visibility', 'creature', 'aggression', 'casters', 'places', 'npcs', 'npc-life', 'chat-npcs', 'dungeons', 'events', 'movement', 'penalties', 'death-corpse', 'effects', 'social', 'chat', 'society', 'kin-loot', 'live', 'quests', 'wiki', 'hovel', 'pvp', 'pvp-resume', 'dupes', 'dupes-resume', 'events-overlap', 'events-resume', 'admin', 'recall-save', 'recall-resume', 'crash', 'crash-resume')) {
      # 'names': a character with stale item names must have them repaired on entry.
      # 'gameplay': combat, experience, corpse loot and regeneration against creatures from the packaged world content.
      # 'loot-use': repeat the corpse pickup checks through the real client's double-click/use path.
      # 'skills': training, raising and untraining, with the costs read from the installed game data.
      # 'hotbar': the quickslot bar kept across logins; the level the game shows (the object's visual stat 0x12E, at entry and
      #           on a level-up); the game's window and HUD layout uploads kept and returned in the next login's options (bit 0x10).
      # 'multiplayer': two players on one server.
      # 'equipment': weapon swaps, refusals, bag order, what a second player sees, and persistence.
      # 'travel': lifestones, recall, portals, death and resurrection (the installed data picks the lifestones and portals).
      # 'death-corpse': a death to a creature's blows; another player refused the corpse; the owner's partial recovery, a full pack,
      #                 then the rest.
      # 'chat': four players: rooms in any script, leaving a room, who-lists, the one-second limit, tells, a fellowship joined and
      #         declined, kingdom talk refused to the unpledged, and a member logging out.
      # 'visibility': three players; one travels away and back six times while the others watch it leave and return.
      # 'creature': a chase, giving up and the walk home, and a kill followed by the respawn (30 s).
      # 'aggression': creatures that start a fight by themselves: notice radius, leash, the level rule and the "only at home" rule.
      # 'places': towns (2002 NPCs placed from the captures, saying their own text) and dungeons (rooms of one landblock
      #           share its frame; a creature sees, notices and chases through rooms its room's stab list names).
      # 'npc-life': NPCs at work (content/npc-life.json): a greeting on walking up, a resident's talk, a vendor's stock and a
      #             purchase worn at once, and a reconstructed giver's hunt counting a kill. 'dungeons': the portal hall beside
      #             Arwic (content/dungeons.json), into the Arwic Mines and out, a level gate, @dungeons.
      # 'events': world events and the storyline (content/events.json): the chapter on entry and by @news, a roaming boss
      #           (grown from a local creature: health, level, size, roaming, vanishing, defeat) and raids on Arwic (gathering
      #           outside, walking in, defended, withdrawing); no raider or boss comes back.
      # 'penalties': vitae (5 points a death, at most 40, earned back with experience, saved) and critical hits (forced with @crit).
      # 'effects': skills' effects from their own 2002 records: Ease Suffering's heal, Flame Bolt's hit and its burn over time;
      #            armour (boots, a shield), weapons for one species only, @trainable.
      # 'kin-loot': a creature of a kind the captures never saw drop anything drops from its kin's table (@hunt kin).
      # 'live': the live world on 5 December 2026: update 1 told on entry and by @update, update 2 not yet, @events, and a kill
      #         worth twice the experience in the Double Experience Weekend.
      # 'quests': update 1's quests on 5 December 2026: a collect quest (mandibles from beetles' corpses, a reward item), a storyline
      #           warden quest (the Sunken Cellars' warden), a kingdom quest (refused until pledged), @quests.
      # 'pvp': Kingsland's PvP rules (content/pvp.json): refused in a town's safe zone, kingdom against kingdom in the Crownless
      #        Field (a kill costs no vitae and is announced), not within one kingdom, and the field taken by the kingdom holding it.
      # 'admin': an account in admins.json uses the host's commands from chat (@host); before and after, it is refused.
      # 'society': trading (@give/@take, @pay), allegiance (@swear/@patron, pass-up, @a, @break) and the kingdoms (@pledge, @k).
      # 'movement': the movement check refuses (walking passes, a self-made 140 m jump is put back, a server-made move passes),
      #             and the world clock (each packet's time follows the real clock's point in the game day).
      # 'recall-save' / 'recall-resume': a binding and a recall's recharge across a server restart (the two phases must stay adjacent).
      # 'crash' / 'crash-resume': the server killed with a player in the world (no shutdown of its own), then started again: the player
      #             signs in again and finds its experience and its item (adjacent too).
      # 'dupes' / 'dupes-resume': no duplicate from both accepting a trade at once, retried accepts, logging off mid-trade or a doubled
      #             pickup, and each sword once where it was after a server restart (the two phases must stay adjacent).
      # 'events-overlap' / 'events-resume': a raid, a boss and an incursion at once, a late arrival told of them, then a restart with
      #             nothing left under way or standing (adjacent too).
      $scenario = switch ($phase) { 'gameplay' { 'combat' } 'multiplayer' { 'multiplayer' } default { $phase } }
      $last = if ($phase -eq 'skills') { $GameDirectory } else { "$evidence\characters.json" }
      # The game directory is also passed as a fifth argument, which only 'travel' reads.
      & dotnet "$evidence\gameplay\GameplayReplay.dll" $scenario $Port $worldContent $last $GameDirectory
      if ($LASTEXITCODE -ne 0) { throw "Gameplay replay ($scenario) failed." }
    } else {
      & dotnet "$evidence\protocol\ProtocolReplay.dll" $Port $phase
      if ($LASTEXITCODE -ne 0) { throw 'Protocol replay failed.' }
    }
    if ($phase -eq 'crash') {
        # An actual crash (the 1.0.00 list's "an actual crash while online ... players reconnect"): the server ended at once, with its
        # player still in the world and no shutdown of its own; 'crash-resume' starts it again as the host's watchdog does.
        Stop-Process -Id $server.Id -Force
        if (-not $server.WaitForExit(5000)) { throw 'The crashed server did not end.' }
        if ($stdout.Result -match 'Error while serving|Dropped a' -or $stderr.Result) { throw "Server reported an error before the crash; see $evidence\$phase-server.log" }
        continue
    }
    $server.StandardInput.WriteLine('stop')
    $server.StandardInput.Flush()
    if (-not $server.WaitForExit(5000)) { throw 'Clean server shutdown timed out.' }
    if ($server.ExitCode -ne 0 -or $stdout.Result -match 'WARNING|Error while serving|Dropped a' -or $stderr.Result) {
        throw "Server reported an error; see $evidence\$phase-server.log"
    }
  } finally {
    if ($server -and -not $server.HasExited) { Stop-Process -Id $server.Id; $server.WaitForExit() }
    if ($stdout) { [IO.File]::WriteAllText("$evidence\$phase-server.log", $stdout.Result) }
    if ($stderr) { [IO.File]::WriteAllText("$evidence\$phase-server.err", $stderr.Result) }
    if ($server) { $server.Dispose() }
  }
}
if ($OnlyPhases.Count -gt 0) {
    Confirm-CandidatePrograms
    Write-Output "Selected replay phases passed: $($selectedPhases -join ', '). Evidence: $evidence"
    return
}
# Every server start backs up the saved characters when they changed; the phases above changed them many times.
$backups = @(Get-ChildItem (Join-Path $evidence 'backups') -Filter 'characters-*.json' -ErrorAction SilentlyContinue)
$minimumBackups = if ($startIndex -eq 0) { 3 } else { 1 } # resumed scenarios can each end with the same empty character list
if ($backups.Count -lt $minimumBackups) { throw "Expected the server starts to have backed up the saved characters; found $($backups.Count) backup(s)." }
if ($startIndex -eq 0 -and (Get-Content (Join-Path $evidence 'keep-server.log') -Raw) -notmatch 'No saved characters to back up yet') { throw 'The first server start did not report that there was nothing to back up yet.' }
Write-Output "PASS  the server starts made $($backups.Count) backups of the saved characters, none before there was anything to save"
if ($GameplayOnly) {
    foreach ($contentReplay in @('GlyphReplay', 'CraftingReplay', 'AdvancedReplay', 'DeathReplay', 'Grade2Replay', 'CombatMusicReplay', 'PlayerCombatReplay', 'ContentReplay')) {
        & dotnet run --project (Join-Path $PSScriptRoot "$contentReplay\$contentReplay.csproj") -c Release -- (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 160)
        if ($LASTEXITCODE -ne 0) { throw "$contentReplay failed." }
    }
    Confirm-CandidatePrograms
    Write-Output "Gameplay replay evidence: $evidence"
    return
}
# Local host controls: starts its own loopback server so stdin commands and multiple clients can be checked together.
& dotnet "$evidence\gameplay\GameplayReplay.dll" host-tools $Port (Join-Path $serverOutput 'MODAC2.Server.exe') "$evidence\host-tools\characters.json" $GameDirectory
if ($LASTEXITCODE -ne 0) { throw 'Host-tools replay failed.' }
# The online-world bridge, on loopback: real server <- host bridge <- WebSocket <- join bridge <- replay client.
& (Join-Path $PSScriptRoot 'Run-TunnelTest.ps1') -ServerDir $serverOutput -GameDirectory $GameDirectory -Port $Port -TunnelPort ($Port + 260) -JoinPort ($Port + 280) -ProtocolReplayPath "$evidence\protocol\ProtocolReplay.dll" -GameplayReplayPath "$evidence\gameplay\GameplayReplay.dll"
# MOD-AC2S Player, the players' program: account creation with a password and PIN, the sealed sign-in, a game session through
# its own bridge and a refused wrong password, against a world with passwords on (loopback).
if (-not $CandidateDirectory) {
    & dotnet build (Join-Path $project 'player\MODAC2.Player.csproj') -c Release -o $playerOutput --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Player program build failed.' }
}
& (Join-Path $PSScriptRoot 'Run-PlayerTest.ps1') -ServerDir $serverOutput -PlayerDir $playerOutput -GameDirectory $GameDirectory -Port ($Port + 20) -ProtocolReplayPath "$evidence\protocol\ProtocolReplay.dll"
if ($LASTEXITCODE -ne 0) { throw 'Player program test failed.' }
# MOD-AC2S Player keeps itself up to date from the site: a newer Player published by a stand-in site on this PC is taken (headless
# and through its window, which restarts as the new version); a wrong SHA-256, a mislabelled package, a path leading out of the
# package and an older Player are refused, leaving the installed copy as it was.
& (Join-Path $PSScriptRoot 'Run-UpdateTest.ps1') -PlayerDir $playerOutput -WorkDir "$evidence\player-update" -HeadlessOnly:$Headless
if ($LASTEXITCODE -ne 0) { throw 'Player update test failed.' }
# The join-link format and the reading of cloudflared's output.
& dotnet run --project (Join-Path $PSScriptRoot 'LinkTests\LinkTests.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Link tests failed.' }
& dotnet run --project (Join-Path $PSScriptRoot 'NpcTests\NpcTests.csproj') -c Release -- $GameDirectory
if ($LASTEXITCODE -ne 0) { throw 'NPC catalog/terrain checks failed.' }
& dotnet run --project (Join-Path $PSScriptRoot 'GlyphReplay\GlyphReplay.csproj') -c Release -- (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 140)
if ($LASTEXITCODE -ne 0) { throw 'Vault glyph replay failed.' }
& dotnet run --project (Join-Path $PSScriptRoot 'CraftingReplay\CraftingReplay.csproj') -c Release -- (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 160)
if ($LASTEXITCODE -ne 0) { throw 'Crafting replay failed.' }
& dotnet run --project (Join-Path $PSScriptRoot 'CraftingReplay\CraftingReplay.csproj') -c Release -- --progression (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 160)
if ($LASTEXITCODE -ne 0) { throw 'Crafting progression replay failed.' }
# Salvaged Iron in a native recipe and the game's own Craft button (build 219), and an armed Salvaging Kit's 20 seconds.
& dotnet run --project (Join-Path $PSScriptRoot 'CraftingReplay\CraftingReplay.csproj') -c Release -- --salvage-craft (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 160)
if ($LASTEXITCODE -ne 0) { throw 'Salvage-to-craft replay failed.' }
& dotnet run --project (Join-Path $PSScriptRoot 'AdvancedReplay\AdvancedReplay.csproj') -c Release -- (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 180)
if ($LASTEXITCODE -ne 0) { throw 'Advanced gameplay replay failed.' }
foreach ($contentReplay in @('DeathReplay', 'Grade2Replay', 'CombatMusicReplay', 'PlayerCombatReplay', 'ContentReplay')) {
    & dotnet run --project (Join-Path $PSScriptRoot "$contentReplay\$contentReplay.csproj") -c Release -- (Join-Path $serverOutput 'MODAC2.Server.exe') $GameDirectory ($Port + 180)
    if ($LASTEXITCODE -ne 0) { throw "$contentReplay failed." }
}
# The launcher: its name, version and build count, and a window that draws at any size.
if (-not $SkipLauncherCheck -and -not $Headless) {
    & (Join-Path $PSScriptRoot 'Run-LauncherCheck.ps1') -OutputDir "$evidence\launcher" -CandidateDirectory $CandidateDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Launcher check failed.' }
}
# The package for another PC, made from the built dist\ folder: the program and nothing of this PC's own.
if (Test-Path (Join-Path $packageDist 'MOD-AC2S.exe')) {
    & (Join-Path $PSScriptRoot 'Run-PackageCheck.ps1') -DistDir $packageDist -WorkDir "$evidence\package" -GameDirectory $GameDirectory
}
# The players' download, made from dist\player: the player program alone, its guide and its library's licence.
if (Test-Path (Join-Path $packageDist 'player\MOD-AC2S Player.exe')) {
    & (Join-Path $PSScriptRoot 'Run-PlayerPackageCheck.ps1') -PlayerDir (Join-Path $packageDist 'player') -WorkDir "$evidence\player-package"
    if ($LASTEXITCODE -ne 0) { throw 'Player package check failed.' }
}
} finally {
  try { [Console]::InputEncoding = $savedInputEncoding } catch { }
}
Write-Output "Replay evidence: $evidence"
Confirm-CandidatePrograms

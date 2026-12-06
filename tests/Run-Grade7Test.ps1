param(
    [Parameter(Mandatory)][string]$PlayerDir,   # a built Player folder that holds Remaster.exe too (the players' package unpacked, or dist\player)
    [Parameter(Mandatory)][string]$WorkDir,
    # The pack the build made (release\MOD-AC2S-Grade7-Layer-N.zip and grade7-layer.json): checked for what it may and may not hold. Optional.
    [string]$PackZip = '',
    [string]$PackManifest = '',
    [switch]$HeadlessOnly
)
# Remastery Grade 7 on the player's PC (player\Grade7.cs, 0.4.90). Here a stand-in site on 127.0.0.1 publishes grade7-layer.json, a small layer pack and the
# files that are fetched from the authors, and a stand-in for Remaster.exe (a script) makes the copy of a small fake game, so the whole path runs in seconds:
# download and check, the copy, the layer put in, the three Kingsland steps, the markers, the Player's own archive check on the result, the rename.
# - Every refusal comes before the long step: a pack or a fetched file with the wrong SHA-256, a pack with a path out of its folder or a file the layer does not use.
# - A source that is already a Remastery copy, or holds a graphics layer, a destination that is something else, a failing build (nothing left behind), a failing
#   step (a warning, the copy still made), a finished copy (taken as it is).
# - The window's Get Grade 10 button (--press-grade7) makes the copy and the Player takes it as its game folder.
# - The real pack (if given) holds no game file, no shader without a licence, only what the layer uses, and its manifest fetches only from the authors.
# The real thing (the installed game, the real Remaster.exe, the real GitHub files) is run by hand: see 1.0.00-CHECKLIST.md.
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
$exe = Join-Path $PlayerDir 'MOD-AC2S Player.exe'
if (-not (Test-Path (Join-Path $PlayerDir 'Remaster.exe'))) { throw "No Remaster.exe in ${PlayerDir}: the Player's package must hold the remastering tool." }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
function Sha([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

# ---------- the real pack ----------
if ($PackZip -ne '') {
    $zip = [IO.Compression.ZipFile]::OpenRead($PackZip)
    try {
        $names = @($zip.Entries | Where-Object { $_.Name.Length -gt 0 } | ForEach-Object { $_.FullName })
        $unlicensed = @($names | Where-Object { $_ -match '(?i)qUINT|UIMask\.fx|ReShadeUI\.fxh' })
        $gameFiles = @($names | Where-Object { $_ -match '(?i)\.dat$|ac2client|\.exe$|portal|cell_|local_' })
        $allowed = @($names | Where-Object { $_ -match '^(d3d8\.dll|d3d9\.dll|ReShade\.ini|ReShadePreset\.ini|graphics-layer-licenses/[A-Za-z0-9_.\-]+\.txt|reshade-shaders/(Shaders|Textures)/[A-Za-z0-9_./\-]+\.(fx|fxh|png))$' })
        Check ($gameFiles.Count -eq 0) "the real pack holds no file of the game ($($gameFiles -join ', '))"
        Check ($unlicensed.Count -eq 0) "the real pack holds no shader whose author gives no licence to pass it on ($($unlicensed -join ', '))"
        Check ($allowed.Count -eq $names.Count -and $names.Count -gt 5) "the real pack holds only what the layer uses ($($names.Count) files)"
        Check (($names -contains 'd3d8.dll') -and ($names -contains 'd3d9.dll') -and ($names -contains 'graphics-layer-licenses/d3d8to9-LICENSE.txt') -and
            ($names -contains 'graphics-layer-licenses/ReShade-LICENSE.txt') -and ($names -contains 'graphics-layer-licenses/THIRD-PARTY-NOTICES.txt')) 'the real pack carries the BSD licences of d3d8to9 and ReShade and its notices'
        Check ((Get-Item $PackZip).Length -lt 8MB) "the real pack is small ($([Math]::Round((Get-Item $PackZip).Length / 1KB)) KB)"
    }
    finally { $zip.Dispose() }
    if ($PackManifest -ne '') {
        $m = Get-Content $PackManifest -Raw | ConvertFrom-Json
        $badUrls = @($m.external | Where-Object { $_.url -notmatch '^https://raw\.githubusercontent\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/[0-9a-f]{40}/' -or $_.sha256 -notmatch '^[0-9a-f]{64}$' })
        Check ($m.sha256 -eq (Sha $PackZip) -and $m.size -eq (Get-Item $PackZip).Length -and $m.file -eq (Split-Path -Leaf $PackZip)) 'the real manifest names the real pack with its SHA-256 and size'
        Check ($badUrls.Count -eq 0 -and @($m.external).Count -ge 7) "the real manifest fetches only from the authors' repositories at a fixed commit, each with its SHA-256 ($(@($m.external).Count) files)"
    }
}

# ---------- a small fake game: the four files the Player asks for, three of them archives the Player's own check accepts ----------
function New-FakeDat([string]$path) {
    $bytes = New-Object byte[] 1024
    [BitConverter]::GetBytes([uint32]0x5442).CopyTo($bytes, 300)
    [BitConverter]::GetBytes([uint32]256).CopyTo($bytes, 304)
    [BitConverter]::GetBytes([uint32]1024).CopyTo($bytes, 308)
    [BitConverter]::GetBytes([uint32]512).CopyTo($bytes, 332)
    [IO.File]::WriteAllBytes($path, $bytes)
}
$game = Join-Path $WorkDir 'game'
New-Item -ItemType Directory -Force -Path $game | Out-Null
[IO.File]::WriteAllBytes((Join-Path $game 'ac2client.exe'), [byte[]](1..64))
foreach ($dat in 'portal.dat', 'cell_1.dat', 'local_English.dat') { New-FakeDat (Join-Path $game $dat) }
Set-Content (Join-Path $game 'Readme.rtf') 'the game'
function Get-GameHashes([string]$folder) { (Get-ChildItem -LiteralPath $folder -Recurse -File | Sort-Object FullName | ForEach-Object { "$($_.FullName.Substring($folder.Length)):$(Sha $_.FullName)" }) -join '|' }
$gameBefore = Get-GameHashes $game

# ---------- the stand-in for Remaster.exe ----------
$stub = Join-Path $WorkDir 'stub-remaster.cmd'
Set-Content -Path $stub -Encoding ASCII -Value @'
@echo off
rem A stand-in for Remaster.exe (tests\Run-Grade7Test.ps1): copies the game the way build-grade7 does and answers the three Kingsland steps.
echo %* >> "%~dp0stub.log"
if "%~1"=="build-grade7" goto build
if "%~1"=="title-page" goto title
if "%~1"=="armor-ethics" goto armor
if "%~1"=="gun-banner" goto banner
exit /b 2
:build
if "%STUB_FAIL%"=="build" (echo the stub cannot build 1>&2 & exit /b 3)
xcopy "%~2" "%~3" /E /I /Q /Y >nul
if errorlevel 1 exit /b 4
echo {"grade": 7} > "%~3\remaster-grade1.json"
echo   100 high-resolution world/skin/equipment surfaces generated...
exit /b 0
:title
echo {"changed": 1}
exit /b 0
:armor
if "%STUB_FAIL%"=="armor" (echo armor failed 1>&2 & exit /b 5)
echo Armor-Ethics: headgear records added: 3; replaced: 0
exit /b 0
:banner
echo GUN banner: replaced.
exit /b 0
'@
$stubLog = Join-Path $WorkDir 'stub.log'

# ---------- the layer pack and the files fetched from the authors, as the stand-in site publishes them ----------
$site = Join-Path $WorkDir 'site'
New-Item -ItemType Directory -Force -Path (Join-Path $site 'download'), (Join-Path $site 'ext') | Out-Null
$extBody = @{ 'qUINT_mxao.fx' = 'technique MXAO { }'; 'UIMask.fx' = 'technique UIMask { }' }
foreach ($n in $extBody.Keys) { [IO.File]::WriteAllText((Join-Path $site "ext\$n"), $extBody[$n]) }
function New-Pack([int]$number, [hashtable]$extra = @{}) {
    $path = Join-Path $site "download\MOD-AC2S-Grade7-Layer-$number.zip"
    if (Test-Path $path) { Remove-Item $path -Force }
    $entries = [ordered]@{
        'd3d8.dll' = 'stand-in d3d8to9'; 'd3d9.dll' = 'stand-in ReShade'; 'ReShade.ini' = '[GENERAL]'; 'ReShadePreset.ini' = 'Techniques=MXAO@qUINT_mxao.fx'
        'reshade-shaders/Shaders/ReShade.fxh' = '// CC0'; 'reshade-shaders/Textures/UIMask.png' = 'png'; 'graphics-layer-licenses/d3d8to9-LICENSE.txt' = 'BSD 2-clause'
    }
    foreach ($k in $extra.Keys) { $entries[$k] = $extra[$k] }
    $archive = [IO.Compression.ZipFile]::Open($path, 'Create')
    try {
        foreach ($k in $entries.Keys) {
            $entry = $archive.CreateEntry($k); $w = New-Object IO.StreamWriter($entry.Open()); $w.Write($entries[$k]); $w.Dispose()
        }
    }
    finally { $archive.Dispose() }
    Get-Item $path
}
function Write-Layer([int]$number, [string]$sha = '', [switch]$BadExternalSha, [string]$externalUrl = '') {
    $zip = Get-Item (Join-Path $site "download\MOD-AC2S-Grade7-Layer-$number.zip")
    if ($sha -eq '') { $sha = Sha $zip.FullName }
    $port = $script:port
    $external = @()
    foreach ($n in 'qUINT_mxao.fx', 'UIMask.fx') {
        $file = Join-Path $site "ext\$n"
        $hash = if ($BadExternalSha -and $n -eq 'UIMask.fx') { '0' * 64 } else { Sha $file }
        $url = if ($externalUrl -ne '') { $externalUrl } else { "http://127.0.0.1:$port/ext/$n" }
        $external += [ordered]@{ path = "reshade-shaders/Shaders/$n"; url = $url; sha256 = $hash; size = (Get-Item $file).Length }
    }
    $m = [ordered]@{ pack = $number; file = $zip.Name; sha256 = $sha; size = $zip.Length; published = '2026-12-02'; external = $external }
    [IO.File]::WriteAllText((Join-Path $site 'grade7-layer.json'), ($m | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding($false)))
}

# The stand-in site: files from $site on a free loopback port (as tests\Run-UpdateTest.ps1 does).
$probe = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0)
$probe.Start(); $port = $probe.LocalEndpoint.Port; $probe.Stop()
$server = Start-Job -ArgumentList $site, $port -ScriptBlock {
    param($root, $port)
    $listener = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $port)
    $listener.Start()
    $inside = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
    try {
    while ($true) {
        if (-not $listener.Pending()) { Start-Sleep -Milliseconds 50; continue }
        $client = $listener.AcceptTcpClient()
        $client.ReceiveTimeout = 5000
        try {
            $stream = $client.GetStream()
            $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::ASCII, $false, 4096, $true)
            $first = $reader.ReadLine()
            while ($true) { $line = $reader.ReadLine(); if ($null -eq $line -or $line -eq '') { break } }
            $path = [Uri]::UnescapeDataString((($first -split ' ')[1] -split '\?')[0]).TrimStart('/') -replace '/', '\'
            $file = [IO.Path]::GetFullPath((Join-Path $root $path))
            if ($file.StartsWith($inside, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $file -PathType Leaf)) {
                $body = [IO.File]::ReadAllBytes($file); $status = '200 OK'
                $type = if ($file.EndsWith('.json')) { 'application/json' } elseif ($file.EndsWith('.zip')) { 'application/zip' } else { 'text/plain' }
            }
            else { $body = [Text.Encoding]::ASCII.GetBytes('not found'); $status = '404 Not Found'; $type = 'text/plain' }
            $head = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 $status`r`nContent-Type: $type`r`nContent-Length: $($body.Length)`r`nConnection: close`r`n`r`n")
            $stream.Write($head, 0, $head.Length); $stream.Write($body, 0, $body.Length); $stream.Flush()
        }
        catch { }
        finally { $client.Close() }
    }
    } finally { $listener.Stop() }
}
$windowed = @()
$savedUrl = $env:MODAC2_PLAYER_UPDATE_URL; $savedTool = $env:MODAC2_REMASTER_TOOL
try {
    $deadline = (Get-Date).AddSeconds(20); $up = $false
    do {
        Start-Sleep -Milliseconds 200
        try { $c = New-Object Net.Sockets.TcpClient; $c.Connect([Net.IPAddress]::Loopback, $port); $c.Close(); $up = $true } catch { }
    } until ($up -or (Get-Date) -gt $deadline)
    if (-not $up) { throw "The stand-in site did not start: $(Receive-Job $server 2>&1)" }

    function Invoke-Grade7([string]$name, [string]$source, [string]$output, [hashtable]$extraEnv = @{}) {
        $report = Join-Path $WorkDir "$name.txt"
        if (Test-Path $report) { Remove-Item $report -Force }
        if (Test-Path $stubLog) { Remove-Item $stubLog -Force }
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = $exe; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
        $info.Arguments = "--grade7 --source `"$source`" --output `"$output`" --data `"$(Join-Path $WorkDir "data-$name")`" --report `"$report`""
        $info.EnvironmentVariables['MODAC2_PLAYER_UPDATE_URL'] = "http://127.0.0.1:$script:port/player-update.json"
        $info.EnvironmentVariables['MODAC2_REMASTER_TOOL'] = $stub
        foreach ($k in $extraEnv.Keys) { $info.EnvironmentVariables[$k] = $extraEnv[$k] }
        $p = [Diagnostics.Process]::Start($info)
        if (-not $p.WaitForExit(180000)) { Stop-Process -Id $p.Id -Force; throw "The Grade 7 run ($name) did not finish." }
        $lines = if (Test-Path -LiteralPath $report) { @(Get-Content -LiteralPath $report) } else { @() }
        $calls = if (Test-Path $stubLog) { @(Get-Content $stubLog) } else { @() }
        [pscustomobject]@{ Code = $p.ExitCode; Text = ($lines -join ' | '); Last = ($lines | Where-Object { $_ -match '^(BUILT|ALREADY|REFUSED)' } | Select-Object -Last 1); Calls = $calls }
    }
    function Test-LeftBehind([string]$output) { (Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath "$output.building") }

    # ----- refused before the long step: nothing is built, and the stand-in tool is never asked to build -----
    $null = New-Pack 2
    Write-Layer 2 -sha ('0' * 64)
    $out = Join-Path $WorkDir 'out-wrong-pack'
    $r = Invoke-Grade7 'wrong-pack-sha' $game $out
    Check ($r.Code -eq 20 -and $r.Text -match 'SHA-256' -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0) "a layer pack that does not match its published SHA-256 is discarded before anything is built ($($r.Last))"

    $null = New-Pack 1
    Write-Layer 1 -BadExternalSha
    $out = Join-Path $WorkDir 'out-wrong-external'
    $r = Invoke-Grade7 'wrong-external-sha' $game $out
    Check ($r.Code -eq 20 -and $r.Text -match 'UIMask\.fx' -and $r.Text -match 'SHA-256' -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0) "a shader fetched from its author that does not match the published SHA-256 is refused before anything is built ($($r.Last))"

    $null = New-Pack 3 @{ '../evil.txt' = 'out of the pack' }
    Write-Layer 3
    $out = Join-Path $WorkDir 'out-escape'
    $r = Invoke-Grade7 'escape' $game $out
    Check ($r.Code -eq 20 -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0 -and -not (Test-Path (Join-Path $WorkDir 'evil.txt')) -and -not (Test-Path (Join-Path $WorkDir 'data-escape\evil.txt'))) "a pack with a path leading out of its folder is refused before anything is unpacked ($($r.Last))"

    $null = New-Pack 4 @{ 'evil.exe' = 'a program' }
    Write-Layer 4
    $out = Join-Path $WorkDir 'out-disallowed'
    $r = Invoke-Grade7 'disallowed' $game $out
    Check ($r.Code -eq 20 -and $r.Text -match 'does not use' -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0) "a pack that holds a file the layer does not use (a program) is refused ($($r.Last))"

    $null = New-Pack 1
    Write-Layer 1 -externalUrl 'https://example.com/x.fx'
    $out = Join-Path $WorkDir 'out-foreign-url'
    $r = Invoke-Grade7 'foreign-url' $game $out
    Check ($r.Code -eq 20 -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0) "a manifest that fetches from anywhere but the authors' repository host is not used ($($r.Last))"

    Write-Layer 1
    $remastered = Join-Path $WorkDir 'game-remastered'
    Copy-Item $game $remastered -Recurse; Set-Content (Join-Path $remastered 'remaster-grade1.json') '{"grade": 6}'
    $out = Join-Path $WorkDir 'out-from-remastered'
    $r = Invoke-Grade7 'from-remastered' $remastered $out
    Check ($r.Code -eq 20 -and $r.Text -match 'already a Remastery copy' -and -not (Test-LeftBehind $out) -and $r.Calls.Count -eq 0) "a Remastery copy is not taken for the installed game ($($r.Last))"
    $layered = Join-Path $WorkDir 'game-layered'
    Copy-Item $game $layered -Recurse; Set-Content (Join-Path $layered 'd3d9.dll') 'someone else''s layer'
    $r = Invoke-Grade7 'from-layered' $layered (Join-Path $WorkDir 'out-from-layered')
    Check ($r.Code -eq 20 -and $r.Text -match 'd3d8\.dll or d3d9\.dll' -and $r.Calls.Count -eq 0) "a folder that already holds a graphics layer is not the game's own ($($r.Last))"
    $r = Invoke-Grade7 'inside-game' $game (Join-Path $game 'inside')
    Check ($r.Code -eq 20 -and $r.Text -match 'outside' -and $r.Calls.Count -eq 0 -and -not (Test-Path (Join-Path $game 'inside'))) "the copy is never made inside the installed game's own folder ($($r.Last))"
    $taken = Join-Path $WorkDir 'out-taken'
    New-Item -ItemType Directory -Path $taken | Out-Null; Set-Content (Join-Path $taken 'mine.txt') 'something else'
    $r = Invoke-Grade7 'taken' $game $taken
    Check ($r.Code -eq 20 -and $r.Text -match 'not a finished Grade 10 copy' -and (Test-Path (Join-Path $taken 'mine.txt')) -and $r.Calls.Count -eq 0) "a folder that is something else is left alone ($($r.Last))"

    # ----- a failing build leaves nothing behind -----
    $out = Join-Path $WorkDir 'out-build-fails'
    $r = Invoke-Grade7 'build-fails' $game $out @{ STUB_FAIL = 'build' }
    Check ($r.Code -eq 20 -and $r.Text -match 'remastering tool stopped' -and -not (Test-LeftBehind $out)) "a remastering tool that fails leaves no copy and no half-made one ($($r.Last))"

    # ----- the good build -----
    $out = Join-Path $WorkDir 'out-good'
    $r = Invoke-Grade7 'good' $game $out
    Check ($r.Code -eq 0 -and $r.Last -like "BUILT*" -and (Test-Path (Join-Path $out 'ac2client.exe')) -and -not (Test-Path "$out.building")) "the Grade 7 copy is made and takes its name only when whole ($($r.Last))"
    $steps = @($r.Calls | ForEach-Object { ($_ -split ' ')[0] })
    Check (($steps -join ',') -eq 'build-grade7,title-page,armor-ethics,gun-banner') "the remastering tool is asked for the build and then the three Kingsland steps, in the launcher's order ($($steps -join ', '))"
    Check ((Get-GameHashes $game) -eq $gameBefore) 'the installed game is not changed (every file, and no new one)'
    $layerManifest = if (Test-Path (Join-Path $out 'graphics-layer.json')) { Get-Content (Join-Path $out 'graphics-layer.json') -Raw | ConvertFrom-Json } else { $null }
    $listed = @($layerManifest.files | ForEach-Object { $_.path })
    $listedOk = $null -ne $layerManifest -and @($layerManifest.files | Where-Object { (Test-Path (Join-Path $out $_.path)) -and (Sha (Join-Path $out $_.path)) -eq $_.sha256.ToLowerInvariant() }).Count -eq $listed.Count
    Check ($listedOk -and $layerManifest.grade -eq 10 -and $layerManifest.wrapper -eq 'd3d8to9' -and $layerManifest.wrapperSha256 -eq (Sha (Join-Path $out 'd3d8.dll')).ToUpperInvariant() -and $layerManifest.reshade -eq (Sha (Join-Path $out 'd3d9.dll')).ToUpperInvariant()) 'its graphics-layer.json lists the layer files with the SHA-256 they have (as Install-GraphicsLayer.ps1 writes it)'
    Check (($listed -contains 'd3d8.dll') -and ($listed -contains 'reshade-shaders\Shaders\qUINT_mxao.fx') -and ($listed -notcontains 'ReShade.ini') -and ($listed -notcontains 'ReShadePreset.ini') -and -not ($listed -match 'licenses')) 'the manifest leaves out ReShade''s settings (it rewrites them as it runs) and the licences, and holds the fetched shaders'
    Check ((Test-Path (Join-Path $out 'ReShade.ini')) -and (Test-Path (Join-Path $out 'ReShadePreset.ini')) -and (Test-Path (Join-Path $out 'graphics-layer-licenses\d3d8to9-LICENSE.txt')) -and (Test-Path (Join-Path $out 'reshade-shaders\Shaders\UIMask.fx'))) 'the settings, the licences (they travel with the DLLs) and the fetched shaders are in the copy'
    $armorMarker = if (Test-Path (Join-Path $out 'kingsland-armor-ethics.json')) { Get-Content (Join-Path $out 'kingsland-armor-ethics.json') -Raw | ConvertFrom-Json } else { $null }
    $portal = Get-Item (Join-Path $out 'portal.dat')
    Check ((Test-Path (Join-Path $out 'kingsland-title-page.json')) -and $null -ne $armorMarker -and $armorMarker.version -eq 12 -and $armorMarker.portal -eq "$($portal.Length):$($portal.LastWriteTimeUtc.Ticks)") 'the launcher''s two markers are written the way the launcher writes them, so it does not run the steps again'
    $mainForm = Get-Content (Join-Path $project 'src\MainForm.cs') -Raw
    Check ($mainForm -match 'private const int ArmorEthicsVersion = (\d+);' -and [int]$Matches[1] -eq 12 -and $mainForm -match 'kingsland-armor-ethics\.json' -and $mainForm -match 'kingsland-title-page\.json') 'the marker version the Player writes is the launcher''s (src\MainForm.cs ArmorEthicsVersion)'
    $leftovers = @(Get-ChildItem -LiteralPath (Join-Path $WorkDir 'data-good\grade7') -ErrorAction SilentlyContinue)
    Check ($leftovers.Count -eq 0) "the downloads are removed once the copy is made ($($leftovers.Count) left)"

    $r = Invoke-Grade7 'again' $game $out
    Check ($r.Code -eq 10 -and $r.Last -like 'ALREADY*' -and $r.Calls.Count -eq 0) "a finished Grade 7 copy is taken as it is, nothing is made again ($($r.Last))"

    # ----- a copy made by an earlier release is brought up to date at Play (0.4.92: the starter cloth hat is a headpiece of its own) -----
    function Invoke-UpdateCopy([string]$folder, [hashtable]$extraEnv = @{}) {
        $report = Join-Path $WorkDir 'update-copy.txt'
        if (Test-Path $report) { Remove-Item $report -Force }
        if (Test-Path $stubLog) { Remove-Item $stubLog -Force }
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = $exe; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
        $info.Arguments = "--update-copy `"$folder`" --report `"$report`""
        $info.EnvironmentVariables['MODAC2_PLAYER_UPDATE_URL'] = "http://127.0.0.1:$script:port/player-update.json"
        $info.EnvironmentVariables['MODAC2_REMASTER_TOOL'] = $stub
        foreach ($k in $extraEnv.Keys) { $info.EnvironmentVariables[$k] = $extraEnv[$k] }
        $p = [Diagnostics.Process]::Start($info)
        if (-not $p.WaitForExit(120000)) { Stop-Process -Id $p.Id -Force; throw 'The copy update did not finish.' }
        $lines = if (Test-Path -LiteralPath $report) { @(Get-Content -LiteralPath $report) } else { @() }
        $calls = if (Test-Path $stubLog) { @(Get-Content $stubLog) } else { @() }
        [pscustomobject]@{ Code = $p.ExitCode; Text = ($lines -join ' | '); Calls = @($calls | ForEach-Object { ($_ -split ' ')[0] }) }
    }
    function Write-OldMarker([string]$folder, [int]$version) {
        $portalFile = Get-Item (Join-Path $folder 'portal.dat')
        Set-Content (Join-Path $folder 'kingsland-armor-ethics.json') -Encoding ASCII -Value (@{ version = $version; portal = "$($portalFile.Length):$($portalFile.LastWriteTimeUtc.Ticks)"; result = 'old' } | ConvertTo-Json)
    }
    $good = Join-Path $WorkDir 'out-good'
    Write-OldMarker $good 11
    # An existing Grade 9 copy migrates on Play and is relabelled only after success.
    $layerPath = Join-Path $good 'graphics-layer.json'; $layerOld = Get-Content $layerPath -Raw | ConvertFrom-Json; $layerOld.grade = 9
    [IO.File]::WriteAllText($layerPath, ($layerOld | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
    $r = Invoke-UpdateCopy $good @{ STUB_FAIL = 'armor' }
    $stale = Get-Content (Join-Path $good 'kingsland-armor-ethics.json') -Raw | ConvertFrom-Json
    Check ($r.Code -eq 20 -and $r.Text -match 'WARNING' -and $stale.version -eq 11 -and (Get-Content $layerPath -Raw | ConvertFrom-Json).grade -eq 9) "a copy of the release before is not marked up to date when the headgear step fails (a warning, and it still starts; marker version $($stale.version))"
    $r = Invoke-UpdateCopy $good
    $fresh = Get-Content (Join-Path $good 'kingsland-armor-ethics.json') -Raw | ConvertFrom-Json
    $freshPortal = Get-Item (Join-Path $good 'portal.dat')
    Check ($r.Code -eq 0 -and ($r.Calls -join ',') -eq 'armor-ethics,gun-banner' -and $fresh.version -eq 12 -and (Get-Content $layerPath -Raw | ConvertFrom-Json).grade -eq 10 -and $fresh.portal -eq "$($freshPortal.Length):$($freshPortal.LastWriteTimeUtc.Ticks)") "a copy of the release before has the headgear step and the banner run and its marker brought to version 12 ($($r.Calls -join ', '))"
    $r = Invoke-UpdateCopy $good
    Check ($r.Code -eq 0 -and $r.Calls.Count -eq 0 -and $r.Text -match 'CURRENT') "a copy that is up to date is left alone: the tool is not asked for anything ($($r.Text))"
    $r = Invoke-UpdateCopy $game
    Check ($r.Code -eq 20 -and $r.Calls.Count -eq 0 -and $r.Text -match 'not a Remastery copy') "the installed game is not a Remastery copy and is never touched ($($r.Text))"
    Check ((Get-GameHashes $game) -eq $gameBefore) 'the installed game is unchanged after the copy updates too'

    # ----- a step that fails is a warning: the copy is made, without that touch -----
    $out = Join-Path $WorkDir 'out-armor-fails'
    $r = Invoke-Grade7 'armor-fails' $game $out @{ STUB_FAIL = 'armor' }
    Check ($r.Code -eq 0 -and $r.Text -match 'WARNING  .*Armor-Ethics' -and (Test-Path (Join-Path $out 'graphics-layer.json')) -and -not (Test-Path (Join-Path $out 'kingsland-armor-ethics.json'))) "a Kingsland step that fails is a warning and the copy is still made ($($r.Last))"

    # ----- through the window -----
    if ($HeadlessOnly) { Write-Output 'SKIP  the window''s Get Grade 10 button (headless checks only)' }
    else {
        Write-Layer 1
        $dataW = Join-Path $WorkDir 'data-window'
        $selftest = Join-Path $WorkDir 'selftest.txt'
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = $exe; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
        $info.Arguments = "--selftest --data `"$dataW`" --link wss://127.0.0.1:9/b#AbCdEfGhIjKlMnOpQrStUv --account gradeseven --password Kingsland2026 --pin 2580 --port 29710 --expect-refusal --report `"$selftest`""
        $p = [Diagnostics.Process]::Start($info)
        if (-not $p.WaitForExit(60000)) { Stop-Process -Id $p.Id -Force }
        $outW = Join-Path $WorkDir 'out-window'
        # (started through the shell, minimised, as Run-UpdateTest.ps1 does: the stand-ins are named in this process's environment, which the Player inherits)
        $env:MODAC2_PLAYER_UPDATE_URL = "http://127.0.0.1:$port/player-update.json"
        $env:MODAC2_REMASTER_TOOL = $stub
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = $exe; $info.UseShellExecute = $true; $info.WindowStyle = 'Minimized'
        $info.Arguments = "--data `"$dataW`" --no-update --press-grade7 `"$game`" --grade7-output `"$outW`""
        $w = [Diagnostics.Process]::Start($info)
        $windowed += $w
        $profileFile = Join-Path $dataW 'profile.json'
        $deadline = (Get-Date).AddSeconds(90); $saved = ''
        do {
            Start-Sleep -Milliseconds 500
            $saved = try { (Get-Content $profileFile -Raw | ConvertFrom-Json).GameFolder } catch { '' }
        } until ($saved -eq $outW -or (Get-Date) -gt $deadline)
        Check ((Test-Path (Join-Path $outW 'graphics-layer.json')) -and $saved -eq $outW -and -not $w.HasExited) 'through its Get Grade 10 button the Player makes the copy and takes it as its game folder (saved in its profile)'
        Check ((Get-GameHashes $game) -eq $gameBefore) 'the installed game is still unchanged after all of it'
    }
}
finally {
    foreach ($p in $windowed) { try { if (-not $p.HasExited) { $p.Kill(); [void]$p.WaitForExit(5000) } } catch { } }
    $env:MODAC2_PLAYER_UPDATE_URL = $savedUrl; $env:MODAC2_REMASTER_TOOL = $savedTool
    Stop-Job $server -ErrorAction SilentlyContinue; Remove-Job $server -Force -ErrorAction SilentlyContinue
}
Write-Output ($(if ($failed -eq 0) { 'ALL GRADE 7 CHECKS PASSED' } else { "$failed FAILED" }))
exit $failed

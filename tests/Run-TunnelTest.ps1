param(
    [Parameter(Mandatory)][string]$ServerDir,   # a built MODAC2.Server
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29240,         # the real server's login port (its play port is +1)
    [int]$TunnelPort = 29500,   # the host bridge's loopback HTTP port
    [int]$JoinPort = 29520,     # where the joining player's bridge listens (its play port is +1)
    [int]$LanPort = 29560,      # the host bridge's listener for players on its own network (Networking grade 3)
    [string]$TunnelUrl = '',    # a public tunnel address in front of the host bridge (the live test); loopback when empty
    [string]$ProtocolReplayPath = '',
    [string]$GameplayReplayPath = ''
)
# Plays through the online-world bridge: real server <- host bridge <- WebSocket <- join bridge <- replay client, with
# passwords on. Without -TunnelUrl it runs on loopback, without Cloudflare.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
# The replays expect the fixed start every character had before characters were rolled (10 health, 25 vigor, a weapon of each kind, no attribute growth).
$env:MODAC2_CLASSIC_START = '1'
$env:MODAC2_KINGSLAND_SCALE = '1'; $env:MODAC2_ATTRIBUTES = '1'; $env:MODAC2_START_AREA_OBJECTS = '1' # (the Crafting Hall and the start's forges, left out of the shipped server since 0.4.94) # the replays count on Kingsland's low-point vitals and attributes (the shipped default since 0.4.93 is the 2002 vitals, no attributes)
$project = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $ServerDir 'MODAC2.Server.exe'
$protocolReplay = if ($ProtocolReplayPath) { $ProtocolReplayPath } else { Join-Path $PSScriptRoot 'ProtocolReplay\bin\Release\net10.0\ProtocolReplay.dll' }
$gameplayReplay = if ($GameplayReplayPath) { $GameplayReplayPath } else { Join-Path $PSScriptRoot 'GameplayReplay\bin\Release\net10.0\GameplayReplay.dll' }
foreach ($needed in $exe, $protocolReplay, $gameplayReplay) { if (-not (Test-Path $needed)) { throw "Missing $needed (build the replay projects first)." } }
$work = Join-Path ([IO.Path]::GetTempPath()) ('modac2-tunnel-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { Write-Output "PASS  $what" } else { Write-Output "FAIL  $what"; $script:failed++ } }

# Output must be drained continuously: the server logs under a lock, so a full pipe would stall it. The collector
# does that on a .NET thread, independent of what this script is doing (it is often blocked in a native command).
Add-Type -TypeDefinition @"
using System.Collections.Concurrent;
using System.Diagnostics;
public sealed class LineCollector
{
    public readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
    public LineCollector(Process process)
    {
        process.OutputDataReceived += (sender, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
        process.BeginOutputReadLine();
    }
}
"@

function Start-Proc([string]$arguments, [string]$password = '') {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $exe; $info.Arguments = $arguments
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    # The joining bridge reads its password from the environment, never from the command line.
    if ($password.Length -gt 0) { $info.EnvironmentVariables['BRIDGE_PASSWORD'] = $password } else { $info.EnvironmentVariables.Remove('BRIDGE_PASSWORD') }
    $p = New-Object Diagnostics.Process; $p.StartInfo = $info; $p.Start() | Out-Null
    [pscustomobject]@{ Process = $p; Collector = (New-Object LineCollector $p); Err = $p.StandardError.ReadToEndAsync() }
}

# A dotnet program (a replay) started the same way, its output collected.
function Start-Dotnet([string]$arguments) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = 'dotnet'; $info.Arguments = $arguments
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $p = New-Object Diagnostics.Process; $p.StartInfo = $info; $p.Start() | Out-Null
    [pscustomobject]@{ Process = $p; Collector = (New-Object LineCollector $p); Err = $p.StandardError.ReadToEndAsync() }
}

function Get-Lines($proc) { return @($proc.Collector.Lines.ToArray()) }

# Waits until an output line matches $pattern (true) or the time runs out (false).
function Wait-Line($proc, [string]$pattern, [double]$seconds) {
    $until = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        if (@(Get-Lines $proc | Where-Object { $_ -match $pattern }).Count -gt 0) { return $true }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $until)
    return $false
}

# Asks the program to stop and waits for it. Returns its exit code (or -1 if it had to be killed).
function Stop-Proc($proc) {
    try { $proc.Process.StandardInput.WriteLine('stop'); $proc.Process.StandardInput.Flush() } catch { }
    if (-not $proc.Process.WaitForExit(6000)) { Stop-Process -Id $proc.Process.Id -Force; $proc.Process.WaitForExit(); return -1 }
    $proc.Process.WaitForExit() # also waits for the output handlers to finish
    return $proc.Process.ExitCode
}

function Wait-Until([scriptblock]$condition, [double]$seconds) {
    $until = [DateTime]::UtcNow.AddSeconds($seconds)
    while ([DateTime]::UtcNow -lt $until) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 100 }
    return $false
}

# A joining bridge that should be turned away: returns its exit code and output (it must end by itself).
function Join-Refused([string]$arguments, [string]$password, [int]$port) {
    $j = Start-Proc "$arguments --port $port" $password; $script:procs += $j
    $exited = $j.Process.WaitForExit(40000)
    if ($exited) { $j.Process.WaitForExit() } else { Stop-Process -Id $j.Process.Id -Force; $j.Process.WaitForExit() }
    return [pscustomobject]@{ Code = $(if ($exited) { $j.Process.ExitCode } else { -1 }); Lines = (Get-Lines $j) }
}

function New-Secret([int]$length) { return -join ((48..57) + (65..90) + (97..122) | Get-Random -Count $length | ForEach-Object { [char]$_ }) }

$savedInputEncoding = [Console]::InputEncoding
try { [Console]::InputEncoding = New-Object Text.UTF8Encoding($false) } catch { }
$procs = @()
# Live (through Cloudflare): nothing that crosses the tunnel may name the project, so the replay client logs in as a neutral
# account (the captured login's own account name would), and the movement replay stands in for the protocol replay (which
# uses that captured login as it is). The server then runs with the default movement check, which the movement replay tests.
$live = $TunnelUrl.Length -gt 0
$replayAccount = if ($live) { 'liveguest' } else { 'modactest' }
$savedReplayAccount = $env:REPLAY_ACCOUNT
if ($live) { $env:REPLAY_ACCOUNT = $replayAccount } else { Remove-Item Env:REPLAY_ACCOUNT -ErrorAction SilentlyContinue }
$worldJson = Join-Path $ServerDir 'content\world.json'
try {
    $data = Join-Path $work 'characters.json'
    # A friend's account from before passwords: it has a character and no password.
    Set-Content -Path $data -Value '[{"Id": 1, "Account": "oldfriend", "Name": "Old Friend", "Species": 1, "Sex": 1}]' -Encoding ascii
    $token = New-Secret 32
    $password = New-Secret 20
    $link = if ($TunnelUrl.Length -gt 0) { ($TunnelUrl -replace '^https://', 'wss://') + "/b#$token" } else { "ws://127.0.0.1:$TunnelPort/b#$token" }
    $badLink = $link -replace '#.*$', '#wrongwrongwrongwrongwrong'

    # The combat replay jumps its client to the creatures, which the default movement check would refuse.
    $moveCheck = if ($live) { '' } else { ' --movecheck log' }
    $server = Start-Proc "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$data`" --dev$moveCheck --live-now `"2026-11-01 12:00`""; $procs += $server
    Check (Wait-Until { [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains ($Port + 1) } 20) 'the game server is up'

    $bridgeHost = Start-Proc "--tunnel-host --token $token --port $Port --tunnel-port $TunnelPort --lan-port $LanPort --passwords on --data `"$data`""; $procs += $bridgeHost
    Check (Wait-Line $bridgeHost 'Tunnel host listening.*Passwords are on' 10) 'the host bridge is listening, with passwords on'
    Check (Wait-Line $bridgeHost "LAN play: players on this network join directly at TCP $LanPort" 10) 'the host bridge also listens for players on its own network'

    # A visitor with the wrong token is turned away.
    $bad = Join-Refused "--join $badLink" '' ($JoinPort + 10)
    Check ($bad.Code -eq 1 -and @($bad.Lines | Where-Object { $_ -match 'refused' }).Count -gt 0) 'a join link with the wrong token is refused'
    Check (Wait-Line $bridgeHost 'Refused a tunnel connection' 3) 'the host logs the refused visitor'

    # A malformed link is rejected before any network use.
    $malformed = Join-Refused "--join not-a-link" '' ($JoinPort + 20)
    Check ($malformed.Code -eq 2) 'a malformed join link is rejected'

    # The Kingsland edition joins only www.mod-ac2.net (or this PC for tests); GH+ AC2 joins any host's encrypted link.
    $openEdition = (Get-Content (Join-Path $project 'Directory.Build.props') -Raw) -match '>Open</Edition>'
    if (-not $openEdition -and -not $live) {
        $foreign = Join-Refused "--join wss://example.com/b#$token" '' ($JoinPort + 30)
        Check ($foreign.Code -eq 2 -and @($foreign.Lines | Where-Object { $_ -match 'joins only Kingsland' }).Count -gt 0) 'the Kingsland bridge refuses any world but www.mod-ac2.net'
    }

    # Without a password, the host's greeting is answered with nothing and the visitor learns why.
    $none = Join-Refused "--join $link" '' ($JoinPort + 30)
    Check ($none.Code -eq 3 -and @($none.Lines | Where-Object { $_ -match 'asks for a password' }).Count -gt 0) 'a visitor without a password is told the world asks for one'

    # The real visitor chooses a password for a new account, then plays as the game would.
    $good = Start-Proc "--join $link --port $JoinPort --account $replayAccount" $password; $procs += $good
    Check (Wait-Line $good 'Connected to the online world' 30) 'the join bridge signs in and connects through the host bridge'
    Check (@(Get-Lines $good | Where-Object { $_ -match "Your password is set for account '$replayAccount'" }).Count -gt 0) '...and the new account''s password is set'
    Check (Wait-Line $bridgeHost "'$replayAccount' signed in through the tunnel from .* and chose its password" 5) 'the host logs the new account and its sign-in'
    $accounts = Get-Content (Join-Path $work 'accounts.json') -Raw
    Check ($accounts -match "`"$replayAccount`"" -and $accounts -notmatch [regex]::Escape($password)) 'accounts.json keeps the account, never the password'

    if ($live) {
        & dotnet $gameplayReplay movement $JoinPort $worldJson $data
        Check ($LASTEXITCODE -eq 0) 'login, create, enter, walking, a refused jump, the world clock, leave and delete all work through the live tunnel'
    } else {
        & dotnet $protocolReplay $JoinPort
        Check ($LASTEXITCODE -eq 0) 'login, character create, enter, leave and delete all work through the bridge'
        & dotnet $gameplayReplay combat $JoinPort $worldJson $data
        Check ($LASTEXITCODE -eq 0) 'combat, loot and saving work through the bridge'
    }
    $joinExit = Stop-Proc $good
    Check ($joinExit -eq 0) 'the join bridge stops cleanly'

    # Players on the host's own network join directly (Networking grade 3): the host's LAN listener, the same token and the same
    # password sign-in, with no trip out to Cloudflare. The latency meter answers there too.
    $lan = Start-Proc "--join ws://127.0.0.1:$LanPort/b#$token --port $($JoinPort + 90) --account $replayAccount" $password; $procs += $lan
    Check (Wait-Line $lan 'Connected to the online world' 30) 'a player joins directly through the host''s LAN listener'
    Check (Wait-Line $bridgeHost "A remote player connected through the tunnel \(LAN\) from 127\.0\.0\.1 as '$replayAccount'" 5) 'the host logs the LAN visit apart from the Cloudflare ones'
    Check (Wait-Line $lan 'Latency \d+ ms to the world' 10) 'the latency meter answers on the LAN join'
    if (-not $live) {
        & dotnet $protocolReplay ($JoinPort + 90)
        Check ($LASTEXITCODE -eq 0) 'login, character create, enter, leave and delete all work through the LAN listener'
    }
    $lanExit = Stop-Proc $lan
    Check ($lanExit -eq 0) 'the LAN join stops cleanly'
    Check (Wait-Line $bridgeHost "The remote player from 127\.0\.0\.1 left the tunnel \(LAN\)" 5) 'the host sees the LAN visitor leave'
    $lanBad = Join-Refused "--join ws://127.0.0.1:$LanPort/b#wrongwrongwrongwrongwrong" '' ($JoinPort + 100)
    Check ($lanBad.Code -ne 0 -and (Wait-Line $bridgeHost 'Refused a LAN connection' 5)) 'a wrong token is refused on the LAN too'

    # A dropped connection comes back by itself (Networking grade 3): the host cuts every WebSocket ("drop-sessions"), the player's bridge joins
    # again, and the game, in the world all the while, is answered by the same session with no new login.
    $keeper = Start-Proc "--join ws://127.0.0.1:$LanPort/b#$token --port $($JoinPort + 110) --account $replayAccount" $password; $procs += $keeper
    Check (Wait-Line $keeper 'Connected to the online world' 30) 'a player joins, to have the connection cut under a game that is in the world'
    $resume = Start-Dotnet "`"$gameplayReplay`" resume $($JoinPort + 110) `"$worldJson`" `"$data`""; $procs += $resume
    Check (Wait-Line $resume 'READY-FOR-DROP' 60) 'the game is in the world and answered'
    $bridgeHost.Process.StandardInput.WriteLine('drop-sessions'); $bridgeHost.Process.StandardInput.Flush()
    Check (Wait-Line $bridgeHost 'Dropped [1-9][0-9]* session' 5) 'the host cuts the WebSocket under the game'
    Check (Wait-Line $keeper 'The connection to the world was lost; joining again' 20) 'the player''s bridge notices it and joins again'
    Check (Wait-Line $keeper 'Joined the world again; the game goes on' 40) '...and is in again'
    Check (Wait-Line $bridgeHost "'$replayAccount' came back from .*: the game goes on where it was" 5) 'the host gives it the game''s old connection back'
    $resumeDone = $resume.Process.WaitForExit(120000)
    if ($resumeDone) { $resume.Process.WaitForExit() }
    foreach ($line in (Get-Lines $resume | Where-Object { $_ -match '^(PASS|FAIL)' })) { Write-Output ('      ' + $line) }
    Check ($resumeDone -and $resume.Process.ExitCode -eq 0) 'the same game session is answered again, with no new login, and stays in touch'
    $null = Stop-Proc $keeper

    # A wrong password is refused, and so is a known account signing in again with it.
    $wrong = Join-Refused "--join $link --account $replayAccount" 'not-the-password' ($JoinPort + 40)
    Check ($wrong.Code -eq 3 -and @($wrong.Lines | Where-Object { $_ -match "Wrong password for account '$replayAccount'" }).Count -gt 0) 'a wrong password is refused'

    # Signed in as one account, the game cannot log in as another (the replay client logs in as $replayAccount).
    $other = Start-Proc "--join $link --port $($JoinPort + 50) --account otherfriend" (New-Secret 16); $procs += $other
    Check (Wait-Line $other 'Connected to the online world' 30) 'another new account signs in'
    if ($live) { & dotnet $gameplayReplay movement ($JoinPort + 50) $worldJson $data *> (Join-Path $work 'other-login.log') }
    else { & dotnet $protocolReplay ($JoinPort + 50) *> (Join-Path $work 'other-login.log') }
    Check ($LASTEXITCODE -ne 0 -and (Wait-Line $bridgeHost "Refused a game login as '$replayAccount' through the tunnel .* signed in as 'otherfriend'" 5)) 'signed in as one account, the game cannot log in as another'
    $null = Stop-Proc $other

    # An account that already has characters and no password cannot be taken by whoever joins first...
    $oldPassword = New-Secret 18
    $old = Join-Refused "--join $link --account oldfriend" $oldPassword ($JoinPort + 60)
    Check ($old.Code -eq 3 -and @($old.Lines | Where-Object { $_ -match 'already has characters on this world but no password yet' }).Count -gt 0) 'an account with characters and no password cannot be claimed'
    # ...until the host opens it (Host controls: Password reset).
    $server.Process.StandardInput.WriteLine('password reset Old Friend'); $server.Process.StandardInput.Flush()
    Check (Wait-Line $server "Host: opened account 'oldfriend'" 5) 'the host opens it by character name'
    $friend = Start-Proc "--join $link --port $($JoinPort + 70) --account oldfriend" $oldPassword; $procs += $friend
    Check ((Wait-Line $friend 'Connected to the online world' 30) -and (Wait-Line $bridgeHost "'oldfriend' signed in through the tunnel from .* and chose its password" 5)) 'after a password reset, the friend chooses the password'
    $null = Stop-Proc $friend

    # A banned account is turned away by the bridge, with the reason.
    $server.Process.StandardInput.WriteLine('ban oldfriend because tunnel test'); $server.Process.StandardInput.Flush()
    Check (Wait-Line $server "Host: banned account 'oldfriend'" 5) 'the host bans the account'
    $banned = Join-Refused "--join $link --account oldfriend" $oldPassword ($JoinPort + 80)
    Check ($banned.Code -eq 3 -and @($banned.Lines | Where-Object { $_ -match "is banned from this world: tunnel test" }).Count -gt 0) 'the bridge turns a banned account away with the reason'

    $hostExit = Stop-Proc $bridgeHost
    Check ($hostExit -eq 0) 'the host bridge stops cleanly'
    Check (@(Get-Lines $bridgeHost | Where-Object { $_ -match 'A remote player connected through the tunnel' }).Count -ge 1 -and
           @(Get-Lines $bridgeHost | Where-Object { $_ -match 'left the tunnel' }).Count -ge 1) 'the host saw the visitor arrive and leave'
    Check (@(Get-Lines $bridgeHost | Where-Object { $_ -match 'WARNING' -and $_ -notmatch 'Refused a tunnel connection|Refused a game login|Refused a LAN connection' }).Count -eq 0) 'the host bridge logged no other warnings'
    $serverExit = Stop-Proc $server
    Check ($serverExit -eq 0) 'the game server stops cleanly'
    Check (@(Get-Lines $server | Where-Object { $_ -match 'WARNING|Error while serving|Dropped a' }).Count -eq 0) 'the game server logged no warnings'
    # Loopback runs two replays through the bridge; the live run one (the refused second login never reaches the server).
    $logins = if ($live) { 1 } else { 2 }
    Check (@(Get-Lines $server | Where-Object { $_ -match 'Login from 127\.0\.0\.1' }).Count -ge $logins) 'the server saw the logins arrive from the host bridge'
} finally {
    foreach ($p in $procs) { if ($p -and $p.Process -and -not $p.Process.HasExited) { Stop-Process -Id $p.Process.Id -Force } }
    try { [Console]::InputEncoding = $savedInputEncoding } catch { }
    if ($null -eq $savedReplayAccount) { Remove-Item Env:REPLAY_ACCOUNT -ErrorAction SilentlyContinue } else { $env:REPLAY_ACCOUNT = $savedReplayAccount }
    foreach ($p in $procs) { if ($p -and $p.Process) { $name = "proc-$($p.Process.Id).log"; Set-Content -Path (Join-Path $work $name) -Value ((Get-Lines $p) -join "`n") -Encoding utf8 } }
}
Write-Output "Tunnel test logs: $work"
if ($failed -gt 0) { throw "$failed tunnel check(s) failed." }
Write-Output 'ALL PASSED'

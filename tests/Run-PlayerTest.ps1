param(
    [Parameter(Mandatory)][string]$ServerDir,   # a built MODAC2.Server (the world and its host bridge)
    [Parameter(Mandatory)][string]$PlayerDir,   # a built MOD-AC2S Player
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29260,         # the world's login port (its play port is +1)
    [int]$TunnelPort = 29560,   # the host bridge's loopback HTTP port
    [int]$PlayerPort = 29620,   # where the player program's bridge listens for the game (its play port is +1)
    [string]$ProtocolReplayPath = ''
)
# MOD-AC2S Player against a world on loopback: real server <- host bridge (passwords on) <- WebSocket <- the player program's own
# bridge <- replay client. The player program creates the account (password and PIN), keeps the sign-in sealed, signs in and
# holds its bridge while the protocol replay plays through it; then a wrong password is refused.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$project = Split-Path -Parent $PSScriptRoot
$server = Join-Path $ServerDir 'MODAC2.Server.exe'
$player = Join-Path $PlayerDir 'MOD-AC2S Player.exe'
$protocolReplay = if ($ProtocolReplayPath) { $ProtocolReplayPath } else { Join-Path $PSScriptRoot 'ProtocolReplay\bin\Release\net10.0\ProtocolReplay.dll' }
foreach ($needed in $server, $player, $protocolReplay) { if (-not (Test-Path $needed)) { throw "Missing $needed." } }
$work = Join-Path ([IO.Path]::GetTempPath()) ('modac2-player-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { Write-Output "PASS  $what" } else { Write-Output "FAIL  $what"; $script:failed++ } }

Add-Type -TypeDefinition @"
using System.Collections.Concurrent;
using System.Diagnostics;
public sealed class PlayerTestLines
{
    public readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
    public PlayerTestLines(Process process)
    {
        process.OutputDataReceived += (sender, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
        process.BeginOutputReadLine();
    }
}
"@
function Start-Server([string]$arguments) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $server; $info.Arguments = $arguments
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $p = New-Object Diagnostics.Process; $p.StartInfo = $info; $p.Start() | Out-Null
    [pscustomobject]@{ Process = $p; Collector = (New-Object PlayerTestLines $p); Err = $p.StandardError.ReadToEndAsync() }
}
function Wait-Line($proc, [string]$pattern, [double]$seconds) {
    $until = [DateTime]::UtcNow.AddSeconds($seconds)
    do { if (@($proc.Collector.Lines.ToArray() | Where-Object { $_ -match $pattern }).Count -gt 0) { return $true }; Start-Sleep -Milliseconds 100 } while ([DateTime]::UtcNow -lt $until)
    return $false
}
function Stop-Server($proc) {
    try { $proc.Process.StandardInput.WriteLine('stop'); $proc.Process.StandardInput.Flush() } catch { }
    if (-not $proc.Process.WaitForExit(6000)) { Stop-Process -Id $proc.Process.Id -Force; $proc.Process.WaitForExit() }
}
# The player program has a window normally; --selftest runs it without one and writes a report.
function Start-Player([string[]]$arguments) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $player; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
    $info.Arguments = ($arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $p = New-Object Diagnostics.Process; $p.StartInfo = $info; $p.Start() | Out-Null
    return $p
}
function Get-Report([string]$path) { if (Test-Path $path) { @(Get-Content $path) } else { @() } }

$procs = @()
$players = @()
try {
    $data = Join-Path $work 'characters.json'
    Set-Content -Path $data -Value '[]' -Encoding ascii
    $token = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ })
    $link = "ws://127.0.0.1:$TunnelPort/b#$token"
    # The protocol replay logs in as its captured account; the player program signs in as that account.
    $account = 'modactest'
    $password = 'Kingsland' + (Get-Random -Minimum 1000 -Maximum 9999)
    $pin = '2580'

    $world = Start-Server "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$data`" --dev --movecheck log --live-now `"2026-11-01 12:00`""; $procs += $world
    $until = [DateTime]::UtcNow.AddSeconds(20)
    do { Start-Sleep -Milliseconds 200; $up = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains ($Port + 1) } until ($up -or [DateTime]::UtcNow -gt $until)
    Check $up 'the world is up'
    $hostBridge = Start-Server "--tunnel-host --token $token --port $Port --tunnel-port $TunnelPort --passwords on --data `"$data`""; $procs += $hostBridge
    Check (Wait-Line $hostBridge 'Tunnel host listening.*Passwords are on' 10) 'its host bridge listens, with passwords on'

    # A new player: the account is created with its password at the first sign-in, sealed under the PIN; then the game plays.
    $report = Join-Path $work 'first.txt'
    $first = Start-Player @('--selftest', '--data', (Join-Path $work 'profile'), '--link', $link, '--account', $account, '--password', $password,
        '--pin', $pin, '--port', $PlayerPort, '--hold', '45', '--report', $report); $players += $first
    $until = [DateTime]::UtcNow.AddSeconds(40)
    while ([DateTime]::UtcNow -lt $until -and -not ((Get-Report $report) -match '^HOLD') -and -not $first.HasExited) { Start-Sleep -Milliseconds 200 }
    Check (((Get-Report $report) -match '^HOLD').Count -gt 0) 'the player program signs in and holds its bridge open for the game'
    Check (Wait-Line $hostBridge "'$account' signed in through the tunnel from .* and chose its password" 5) 'the world created the account with the password the player chose'
    $accounts = Get-Content (Join-Path $work 'accounts.json') -Raw
    Check ($accounts -match "`"$account`"" -and $accounts -notmatch [regex]::Escape($password)) 'the world keeps the account, never the password'
    & dotnet $protocolReplay $PlayerPort
    Check ($LASTEXITCODE -eq 0) 'through the player program: login, character create, enter, leave and delete'
    if (-not $first.WaitForExit(60000)) { Stop-Process -Id $first.Id -Force }
    $lines = Get-Report $report
    $lines | Where-Object { $_ -match '^(PASS|FAIL)' } | ForEach-Object { Write-Output "      $_" }
    Check ($first.ExitCode -eq 0 -and ($lines -contains 'ALL PASSED')) "the player program's own checks pass ($(@($lines | Where-Object { $_ -match '^PASS' }).Count) of them)"

    # Account grade 3: the player changes its own password (the sealed sign-in and the world's check value both), then the world takes only the new one.
    $report = Join-Path $work 'change.txt'
    $newPassword = 'Changed' + (Get-Random -Minimum 1000 -Maximum 9999)
    $changer = Start-Player @('--selftest', '--data', (Join-Path $work 'profile3'), '--link', $link, '--account', $account, '--password', $password,
        '--pin', '2580', '--port', ($PlayerPort + 20), '--change-to', $newPassword, '--report', $report); $players += $changer
    if (-not $changer.WaitForExit(90000)) { Stop-Process -Id $changer.Id -Force }
    $lines = Get-Report $report
    $lines | Where-Object { $_ -match '^(PASS|FAIL)' } | ForEach-Object { Write-Output "      $_" }
    Check ($changer.ExitCode -eq 0 -and ($lines -contains 'ALL PASSED') -and (($lines -match 'the old password is turned away').Count -gt 0) -and (($lines -match 'a change with a wrong current password is refused').Count -gt 0)) 'the player changes its own password (a wrong current one is refused first): the world takes the new one and turns the old one away'
    Check (Wait-Line $hostBridge "'$account' changed its password from" 5) 'the host bridge logged the change'
    $accounts = Get-Content (Join-Path $work 'accounts.json') -Raw
    Check ($accounts -notmatch [regex]::Escape($newPassword) -and $accounts -notmatch [regex]::Escape($password)) 'the world still keeps neither password in clear'

    # The same account with another password is turned away by the world.
    $report = Join-Path $work 'wrong.txt'
    $wrong = Start-Player @('--selftest', '--data', (Join-Path $work 'profile2'), '--link', $link, '--account', $account, '--password', 'Different99',
        '--pin', '1357', '--port', ($PlayerPort + 10), '--expect-refusal', '--report', $report); $players += $wrong
    if (-not $wrong.WaitForExit(60000)) { Stop-Process -Id $wrong.Id -Force }
    $lines = Get-Report $report
    Check ($wrong.ExitCode -eq 0 -and (($lines -match 'the world refuses this sign-in: .*Wrong password').Count -gt 0)) "a wrong password is refused by the world ($((@($lines -match 'refuses') + '')[0]))"
}
finally {
    foreach ($p in $players) { if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force } }
    foreach ($p in $procs) { if ($p -and -not $p.Process.HasExited) { Stop-Server $p } }
    [IO.File]::WriteAllText((Join-Path $work 'world.log'), (($world.Collector.Lines.ToArray()) -join "`n"))
    [IO.File]::WriteAllText((Join-Path $work 'host-bridge.log'), (($hostBridge.Collector.Lines.ToArray()) -join "`n"))
}
Write-Output ($(if ($failed -eq 0) { 'ALL PLAYER CHECKS PASSED' } else { "$failed FAILED" }))
Write-Output "Evidence: $work"
exit $failed

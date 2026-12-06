param(
    [string]$ServerDir = '',   # the built server (default: dist\server next to this folder)
    [string]$PlayerDir = '',   # the built Player (default: dist\player)
    [int]$TunnelPort = 29735,
    [int]$GamePort = 29730
)
# The messenger (0.4.94): a bridge on this PC with passwords on and nothing else (no game world is needed: the messenger is a session of the bridge's own), and the Player's own
# messenger client run against it by `MOD-AC2S Player.exe --messenger-test`, which makes the accounts alice, bob and dora in the bridge's folder and checks sign-in, friends,
# messages to accounts in and out of the game, presence and the limits. Prints PASS/FAIL lines; the exit code is the number of failures.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$project = Split-Path -Parent $PSScriptRoot
if ($ServerDir -eq '') { $ServerDir = Join-Path $project 'dist\server' }
if ($PlayerDir -eq '') { $PlayerDir = Join-Path $project 'dist\player' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('messenger-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$data = Join-Path $work 'characters.json'
Set-Content -Path $data -Value '[]' -Encoding ascii
$token = -join ((48..57) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ })
$report = Join-Path $work 'report.txt'
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = Join-Path $ServerDir 'MODAC2.Server.exe'
$info.Arguments = "--tunnel-host --token $token --port $GamePort --tunnel-port $TunnelPort --lan-port 0 --passwords on --data `"$data`""
$info.UseShellExecute = $false; $info.CreateNoWindow = $true
$info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
$bridge = New-Object Diagnostics.Process; $bridge.StartInfo = $info
$bridge.Start() | Out-Null
$out = $bridge.StandardOutput.ReadToEndAsync(); $err = $bridge.StandardError.ReadToEndAsync()
$code = 1
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while ([DateTime]::UtcNow -lt $deadline) {
        try { $r = Invoke-WebRequest -Uri "http://127.0.0.1:$TunnelPort/" -UseBasicParsing -TimeoutSec 2; if ($r.Content -eq 'ok') { break } } catch { Start-Sleep -Milliseconds 300 }
    }
    $player = Join-Path $PlayerDir 'MOD-AC2S Player.exe'
    $p = Start-Process -FilePath $player -ArgumentList '--messenger-test', '--link', "ws://127.0.0.1:$TunnelPort/b#$token", '--accounts', "`"$work`"", '--report', "`"$report`"" -PassThru -Wait -WindowStyle Hidden
    $code = $p.ExitCode
    if (Test-Path $report) { Get-Content $report } else { Write-Output 'FAIL  the messenger test wrote no report' }
    Write-Output ("messenger test: exit $code")
} finally {
    try { $bridge.StandardInput.WriteLine('stop'); $bridge.StandardInput.Flush() } catch { }
    if (-not $bridge.WaitForExit(8000)) { $bridge.Kill($true) }
    Set-Content -Path (Join-Path $work 'bridge.log') -Value ($out.Result + $err.Result) -Encoding utf8
}
exit $code

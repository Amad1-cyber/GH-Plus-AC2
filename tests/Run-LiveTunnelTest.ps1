param(
    [Parameter(Mandatory)][string]$ServerDir,   # a built MODAC2.Server
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29800,
    [int]$JoinPort = 29820
)
# The live online test: the tunnel test (passwords on) through a real Cloudflare quick tunnel instead of loopback.
# It opens a scratch server (its own empty characters file, never the host's) to the internet for a few minutes, through a
# random address and a random join token, and closes everything at the end. Run it only with the host's agreement.
# Nothing sent names the project: cloudflared's own request, the path /b, a random token, neutral account names.
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$cloudflared = Join-Path $env:LOCALAPPDATA 'MOD-AC2S\cloudflared\2026.11.2\cloudflared.exe'
$pinned = '555b46c85582461d189cac30d14ad05480d612613801be9f110b8ce08c5b2113'   # the launcher's pinned release (src\OnlineWorld.cs)
if (-not (Test-Path $cloudflared)) { throw "cloudflared is not installed yet: press Host online in the launcher once, or download it there." }
if ((Get-FileHash -Algorithm SHA256 $cloudflared).Hash -ne $pinned) { throw 'cloudflared does not match its published checksum.' }

$work = Join-Path ([IO.Path]::GetTempPath()) ('live-tunnel-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$listener = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback, 0); $listener.Start()
$tunnelPort = $listener.LocalEndpoint.Port; $listener.Stop()

Add-Type -TypeDefinition @"
using System.Collections.Concurrent;
using System.Diagnostics;
public sealed class LiveLines
{
    public readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
    public LiveLines(Process process)
    {
        process.OutputDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
        process.ErrorDataReceived += (s, e) => { if (e.Data != null) Lines.Enqueue(e.Data); };
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
    }
}
"@
$tunnel = $null
try {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $cloudflared; $info.Arguments = "tunnel --url http://127.0.0.1:$tunnelPort --no-autoupdate"
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.WorkingDirectory = $work
    $info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
    $tunnel = New-Object Diagnostics.Process; $tunnel.StartInfo = $info; $tunnel.Start() | Out-Null
    $lines = New-Object LiveLines $tunnel
    $url = $null; $registered = $false
    $until = [DateTime]::UtcNow.AddSeconds(90)
    while ([DateTime]::UtcNow -lt $until -and -not ($url -and $registered)) {
        foreach ($line in $lines.Lines.ToArray()) {
            if (-not $url) { foreach ($m in [regex]::Matches($line, 'https://[a-z0-9][a-z0-9-]*\.trycloudflare\.com')) { if ($m.Value -ne 'https://api.trycloudflare.com') { $url = $m.Value } } }
            if ($line -match 'Registered tunnel connection') { $registered = $true }
        }
        if ($tunnel.HasExited) { throw 'cloudflared stopped before it opened a tunnel. See its output in the work folder.' }
        Start-Sleep -Milliseconds 200
    }
    if (-not ($url -and $registered)) { throw 'Cloudflare did not open a quick tunnel within 90 seconds.' }
    Write-Output "PASS  Cloudflare opened a quick tunnel ($url) to the host bridge's port $tunnelPort"
    $name = ([Uri]$url).Host
    $resolved = $false
    for ($i = 0; $i -lt 30 -and -not $resolved; $i++) {
        try { $null = [Net.Dns]::GetHostAddresses($name); $resolved = $true } catch { Start-Sleep -Seconds 2 }
    }
    if (-not $resolved) { throw "The new address $name did not resolve within a minute." }
    Write-Output 'PASS  the new address resolves'
    Start-Sleep -Seconds 3

    & (Join-Path $PSScriptRoot 'Run-TunnelTest.ps1') -ServerDir $ServerDir -GameDirectory $GameDirectory -Port $Port -TunnelPort $tunnelPort -JoinPort $JoinPort -TunnelUrl $url
} finally {
    if ($tunnel -and -not $tunnel.HasExited) { Stop-Process -Id $tunnel.Id -Force; $tunnel.WaitForExit() }
    if ($lines) { Set-Content -Path (Join-Path $work 'cloudflared.log') -Value ($lines.Lines.ToArray() -join "`n") -Encoding utf8 }
    Write-Output "Live test logs: $work (cloudflared stopped: the address no longer works)"
}

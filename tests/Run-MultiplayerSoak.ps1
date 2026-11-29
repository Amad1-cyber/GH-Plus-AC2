param(
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [string]$ServerDir = '',
    [double]$Seconds = 14400,
    [int]$Port = 29430,
    [string]$EvidenceDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $ServerDir) { $ServerDir = Join-Path $project 'dist\server' }
if (-not $EvidenceDirectory) { $EvidenceDirectory = Join-Path $project ('artifacts\multiplayer-soak-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
if (Test-Path -LiteralPath $EvidenceDirectory) { throw 'Choose a new evidence directory; existing data is never overwritten.' }
New-Item -ItemType Directory -Path $EvidenceDirectory | Out-Null
$EvidenceDirectory = (Resolve-Path -LiteralPath $EvidenceDirectory).Path
$build = Join-Path $EvidenceDirectory 'replay'
& dotnet build (Join-Path $PSScriptRoot 'GameplayReplay\GameplayReplay.csproj') -c Release -o $build --no-restore --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Replay build failed.' }
$savedEncoding = [Console]::InputEncoding
[Console]::InputEncoding = New-Object Text.UTF8Encoding($false)
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = (Resolve-Path (Join-Path $ServerDir 'MODAC2.Server.exe')).Path
$save = Join-Path $EvidenceDirectory 'characters.json'
$info.Arguments = "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$save`" --dev --movecheck log --live-now `"2026-11-01 12:00`""
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$server = New-Object Diagnostics.Process
$server.StartInfo = $info
try {
    $server.Start() | Out-Null
    $stdout = $server.StandardOutput.ReadToEndAsync()
    $stderr = $server.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(40)
    while ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -notcontains ($Port + 1)) {
        if ($server.HasExited) { throw 'Soak server exited during startup.' }
        if ([DateTime]::UtcNow -gt $deadline) { throw 'Soak server did not become ready.' }
        Start-Sleep -Milliseconds 100
    }
    Write-Output "EVIDENCE=$EvidenceDirectory"
    & dotnet (Join-Path $build 'GameplayReplay.dll') soak $Port (Join-Path $ServerDir 'content\world.json') $save $Seconds
    $result = $LASTEXITCODE
} finally {
    if ($server.Id -and -not $server.HasExited) {
        $server.StandardInput.WriteLine('stop'); $server.StandardInput.Flush()
        if (-not $server.WaitForExit(15000)) { $server.Kill($true); $server.WaitForExit() }
    }
    if ($stdout) { [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'server.log'), $stdout.Result + $stderr.Result) }
    [Console]::InputEncoding = $savedEncoding
    $server.Dispose()
}
exit $result

param(
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [string]$ServerDir = '',
    [double]$Seconds = 14400,
    [int]$Port = 29430,
    [string]$EvidenceDirectory = '',
    [ValidateSet(3, 4)][int]$PlayerCount = 3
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
$candidateExe = Join-Path $ServerDir 'MODAC2.Server.exe'
$candidateVersion = (Get-Item -LiteralPath $candidateExe).VersionInfo.FileVersion
$candidateHash = (Get-FileHash -LiteralPath $candidateExe -Algorithm SHA256).Hash
# The server writes its World Craft cache beside the executable, even with an isolated character store.
$scratchServer = Join-Path $EvidenceDirectory 'server'
$scratchContent = Join-Path $scratchServer 'content'
New-Item -ItemType Directory -Path $scratchContent | Out-Null
Get-ChildItem -LiteralPath $ServerDir -File | Where-Object {
    $_.Extension -in '.exe', '.dll', '.txt' -or $_.Name -like '*.deps.json' -or $_.Name -like '*.runtimeconfig.json'
} | Copy-Item -Destination $scratchServer
Get-ChildItem -LiteralPath (Join-Path $ServerDir 'content') -Filter '*.json' -File | Copy-Item -Destination $scratchContent
$scratchExe = Join-Path $scratchServer 'MODAC2.Server.exe'
if ((Get-FileHash -LiteralPath $scratchExe -Algorithm SHA256).Hash -ne $candidateHash) {
    throw 'The isolated soak server does not match the candidate.'
}
$savedEncoding = [Console]::InputEncoding
[Console]::InputEncoding = New-Object Text.UTF8Encoding($false)
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = $scratchExe
$save = Join-Path $EvidenceDirectory 'characters.json'
$info.Arguments = "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$save`" --dev --movecheck log --live-now `"2026-11-01 12:00`""
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardInput = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
$server = New-Object Diagnostics.Process
$server.StartInfo = $info
$startupLog = New-Object Text.StringBuilder
$startupLine = $null
$started = $false
$stdout = $null
$stderr = $null
try {
    $started = $server.Start()
    $stderr = $server.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(40)
    $readyMessage = "listening on 127.0.0.1, UDP $Port and $($Port + 1)."
    do {
        $startupLine = $server.StandardOutput.ReadLineAsync()
        while (-not $startupLine.Wait(100)) {
            if ([DateTime]::UtcNow -gt $deadline) { throw 'Soak server did not become ready.' }
        }
        $line = $startupLine.Result
        $startupLine = $null
        if ($null -eq $line) { throw 'Soak server closed its output before startup finished.' }
        [void]$startupLog.AppendLine($line)
        if ([DateTime]::UtcNow -gt $deadline) { throw 'Soak server did not become ready.' }
    } until ($line.Contains($readyMessage))
    $stdout = $server.StandardOutput.ReadToEndAsync()
    Write-Output "EVIDENCE=$EvidenceDirectory"
    "CANDIDATE $candidateVersion; server SHA-256 $candidateHash; $PlayerCount simulated clients; $Seconds seconds requested." |
        Tee-Object -FilePath (Join-Path $EvidenceDirectory 'soak.log')
    & dotnet (Join-Path $build 'GameplayReplay.dll') soak $Port (Join-Path $scratchContent 'world.json') $save $Seconds $PlayerCount |
        Tee-Object -FilePath (Join-Path $EvidenceDirectory 'soak.log') -Append
    $result = $LASTEXITCODE
} finally {
    if ($started -and -not $server.HasExited) {
        $server.StandardInput.WriteLine('stop'); $server.StandardInput.Flush()
        if (-not $server.WaitForExit(15000)) { $server.Kill(); $server.WaitForExit() }
    }
    if ($stderr) {
        if ($startupLine -and $null -ne $startupLine.Result) { [void]$startupLog.AppendLine($startupLine.Result) }
        $remainingOutput = if ($stdout) { $stdout.Result } else { $server.StandardOutput.ReadToEnd() }
        [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'server.log'), $startupLog.ToString() + $remainingOutput + $stderr.Result)
    }
    [Console]::InputEncoding = $savedEncoding
    $server.Dispose()
}
exit $result

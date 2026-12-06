param(
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [string]$ServerDir = '',
    [double]$Seconds = 14400,
    [int]$Port = 29430,
    [string]$EvidenceDirectory = '',
    [ValidateSet(3, 4)][int]$PlayerCount = 3
)
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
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
$candidatePrograms = @{}
Get-ChildItem -LiteralPath $ServerDir -File | Where-Object Extension -in '.exe', '.dll' | ForEach-Object {
    $candidatePrograms[$_.Name] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
}
# The server writes its World Craft cache beside the executable, even with an isolated character store.
$scratchServer = Join-Path $EvidenceDirectory 'server'
$scratchContent = Join-Path $scratchServer 'content'
New-Item -ItemType Directory -Path $scratchContent | Out-Null
Get-ChildItem -LiteralPath $ServerDir -File | Where-Object {
    $_.Extension -in '.exe', '.dll', '.txt' -or $_.Name -like '*.deps.json' -or $_.Name -like '*.runtimeconfig.json'
} | Copy-Item -Destination $scratchServer
# Not the host's own World Craft document (content\world-craft.json): the live world's edits are not part of the build soaked (5 December 2026).
Get-ChildItem -LiteralPath (Join-Path $ServerDir 'content') -Filter '*.json' -File | Where-Object { $_.Name -ne 'world-craft.json' } | Copy-Item -Destination $scratchContent
$scratchExe = Join-Path $scratchServer 'MODAC2.Server.exe'
foreach ($program in $candidatePrograms.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $scratchServer $program) -Algorithm SHA256).Hash -ne $candidatePrograms[$program]) {
        throw "The isolated soak server differs from the candidate: $program"
    }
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
$serverStoppedCleanly = $false
$serverLog = Join-Path $EvidenceDirectory 'server.log'
$soakLog = Join-Path $EvidenceDirectory 'soak.log'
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
    "CANDIDATE $candidateVersion; server SHA-256 $($candidatePrograms['MODAC2.Server.exe']); assembly SHA-256 $($candidatePrograms['MODAC2.Server.dll']); $PlayerCount simulated clients; $Seconds seconds requested." |
        Tee-Object -FilePath $soakLog
    & dotnet (Join-Path $build 'GameplayReplay.dll') soak $Port (Join-Path $scratchContent 'world.json') $save $Seconds $PlayerCount |
        Tee-Object -FilePath $soakLog -Append
    $result = $LASTEXITCODE
} finally {
    if ($started -and -not $server.HasExited) {
        $server.StandardInput.WriteLine('stop'); $server.StandardInput.Flush()
        if ($server.WaitForExit(15000)) { $serverStoppedCleanly = $server.ExitCode -eq 0 }
        else { $server.Kill(); $server.WaitForExit() }
    }
    if ($stderr) {
        if ($startupLine -and $null -ne $startupLine.Result) { [void]$startupLog.AppendLine($startupLine.Result) }
        $remainingOutput = if ($stdout) { $stdout.Result } else { $server.StandardOutput.ReadToEnd() }
        $serverErrors = $stderr.Result
        [IO.File]::WriteAllText($serverLog, $startupLog.ToString() + $remainingOutput + $serverErrors)
    }
    [Console]::InputEncoding = $savedEncoding
    $server.Dispose()
}
if ($result -ne 0) { exit $result }
if (-not $serverStoppedCleanly -or $serverErrors -or (Select-String -LiteralPath $serverLog -Pattern 'WARNING|Error while serving|Dropped a' -Quiet)) {
    throw "The soak server reported an error or failed to stop cleanly. See $serverLog"
}
foreach ($directory in @($ServerDir, $scratchServer)) {
    foreach ($program in $candidatePrograms.Keys) {
        if ((Get-FileHash -LiteralPath (Join-Path $directory $program) -Algorithm SHA256).Hash -ne $candidatePrograms[$program]) {
            throw "A server program changed during the soak: $(Join-Path $directory $program)"
        }
    }
}
"PASS all $($candidatePrograms.Count) server programs retained their SHA-256 hashes and the isolated server stopped cleanly." |
    Tee-Object -FilePath $soakLog -Append
exit 0

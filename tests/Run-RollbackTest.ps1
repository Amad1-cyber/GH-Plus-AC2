param(
    [Parameter(Mandatory)][string]$CandidateZip,
    [Parameter(Mandatory)][string]$RollbackZip,
    [Parameter(Mandatory)][string]$WorkDir,
    [string]$GameDirectory = "C:\Program Files (x86)\Microsoft Games\Asheron's Call 2",
    [int]$Port = 29650
)
$ErrorActionPreference = 'Stop'
# Below normal priority, which every server, client and build this starts inherits: a game played on the same PC comes first
# (5 December 2026: the game went "Not Responding" for moments while a suite ran beside it).
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch { }
$ProgressPreference = 'SilentlyContinue'
$CandidateZip = (Resolve-Path -LiteralPath $CandidateZip).Path
$RollbackZip = (Resolve-Path -LiteralPath $RollbackZip).Path
$WorkDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDir)
if (Test-Path -LiteralPath $WorkDir) { throw 'Choose an unused scratch directory.' }
$candidate = Join-Path $WorkDir 'candidate'
$rollback = Join-Path $WorkDir 'rollback'
New-Item -ItemType Directory -Path $WorkDir | Out-Null

$packageHashes = @{}
foreach ($zip in $CandidateZip, $RollbackZip) { $packageHashes[$zip] = (Get-FileHash -LiteralPath $zip).Hash }
Expand-Archive -LiteralPath $CandidateZip -DestinationPath $candidate
Expand-Archive -LiteralPath $RollbackZip -DestinationPath $rollback
$replay = Join-Path $WorkDir 'replay'
& dotnet build (Join-Path $PSScriptRoot 'ProtocolReplay\ProtocolReplay.csproj') -c Release -o $replay --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Protocol replay build failed.' }

function Invoke-Check([string]$folder, [string[]]$mode) {
    $busy = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port
    if ($Port -in $busy -or ($Port + 1) -in $busy) { throw "Rollback test UDP ports $Port/$($Port + 1) are already in use." }
    $serverDir = Join-Path $folder 'server'
    $save = Join-Path $serverDir 'characters.json'
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = Join-Path $serverDir 'MODAC2.Server.exe'
    $info.WorkingDirectory = $serverDir
    $info.Arguments = "--bind 127.0.0.1 --port $Port --dats `"$GameDirectory`" --data `"$save`" --dev --movecheck log"
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.EnvironmentVariables['MODAC2_CLASSIC_START'] = '1'
    $info.EnvironmentVariables['MODAC2_KINGSLAND_SCALE'] = '1'
    $server = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $server.StandardOutput.ReadToEndAsync()
        $stderr = $server.StandardError.ReadToEndAsync()
        $deadline = [datetime]::UtcNow.AddSeconds(30)
        do {
            Start-Sleep -Milliseconds 100
            $ready = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners().Port -contains ($Port + 1)
        } until ($ready -or $server.HasExited -or [datetime]::UtcNow -ge $deadline)
        if (-not $ready -or $server.HasExited) { throw 'The rollback test server failed to start.' }
        & dotnet (Join-Path $replay 'ProtocolReplay.dll') $Port @mode
        if ($LASTEXITCODE -ne 0) { throw "The protocol check failed in $folder." }
        $server.StandardInput.WriteLine('stop')
        $server.StandardInput.Flush()
        if (-not $server.WaitForExit(15000) -or $server.ExitCode -ne 0) { throw 'The scratch server did not stop cleanly.' }
        if ($stdout.Result -match 'WARNING|Error while serving|Dropped a' -or $stderr.Result) { throw 'The scratch server logged an error.' }
        Write-Output "PASS  $((Get-Item -LiteralPath $info.FileName).VersionInfo.FileVersion) stops cleanly on loopback."
    } finally {
        if (-not $server.HasExited) { $server.Kill(); $server.WaitForExit() }
        $stdout.Result | Set-Content -LiteralPath (Join-Path $folder 'server.log') -Encoding UTF8
        if ($stderr.Result) { $stderr.Result | Set-Content -LiteralPath (Join-Path $folder 'server.stderr.log') -Encoding UTF8 }
        $server.Dispose()
    }
}

$savedEncoding = [Console]::InputEncoding
try {
    [Console]::InputEncoding = New-Object Text.UTF8Encoding($false)
    Invoke-Check $candidate @('keep')
    $saved = Join-Path $candidate 'server\characters.json'
    $hash = (Get-FileHash -LiteralPath $saved).Hash
    $backup = Join-Path $WorkDir 'characters-backup.json'
    Copy-Item -LiteralPath $saved -Destination $backup
    Copy-Item -LiteralPath $backup -Destination (Join-Path $rollback 'server\characters.json')
    Invoke-Check $rollback @('resume', 'keep')
    if ((Get-FileHash -LiteralPath $backup).Hash -ne $hash -or (Get-FileHash -LiteralPath $saved).Hash -ne $hash) {
        throw 'The rollback changed its source save or backup.'
    }
    foreach ($zip in $packageHashes.Keys) {
        if ((Get-FileHash -LiteralPath $zip).Hash -ne $packageHashes[$zip]) { throw 'A source package changed during the drill.' }
        Write-Output "PASS  $(Split-Path -Leaf $zip) retains SHA-256 $($packageHashes[$zip])."
    }
    Write-Output 'PASS  The candidate save and backup remained byte for byte intact.'
    Write-Output 'ALL ROLLBACK CHECKS PASSED'
} finally {
    [Console]::InputEncoding = $savedEncoding
}

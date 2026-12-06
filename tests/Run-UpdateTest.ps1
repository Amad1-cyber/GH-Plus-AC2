param(
    [Parameter(Mandatory)][string]$PlayerDir,   # a built Player program: the copy "installed" on a player's PC
    [Parameter(Mandatory)][string]$WorkDir,
    [switch]$HeadlessOnly
)
# MOD-AC2S Player keeps itself up to date with what www.mod-ac2.net publishes (player\Updater.cs, 0.4.32). Here a small web
# server on 127.0.0.1 stands in for the site: it publishes player-update.json and the zip under /download/, as site\deploy.ps1
# does. The newer Player is the same program built with a higher build count and packaged by the release's own script.
# - An older Player published, a wrong SHA-256, a package whose program is not the version it claims and a package with a path
#   leading out of its folder are each refused, and the installed copy is left as it was.
# - The newer Player is taken: headless (--update), then once more (up to date; what the update set aside is removed), and
#   through the Player's window (started minimised: it downloads, puts the files in place and starts the new version).
# - The Update button (0.4.88, pressed through --press-update with the start-up check off) does the same on request; on the newest Player it changes nothing.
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
$exeName = 'MOD-AC2S Player.exe'
$installedVersion = (Get-Item -LiteralPath (Join-Path $PlayerDir $exeName)).VersionInfo.FileVersion
$parts = $installedVersion.Split('.')
$version = "$($parts[0]).$($parts[1]).$($parts[2])"
$newerBuild = [int]$parts[3] + 1000
$newerVersion = "$version.$newerBuild"

# The newer Player, packaged as a release is.
$newer = Join-Path $WorkDir 'newer'
& dotnet build (Join-Path $project 'player\MODAC2.Player.csproj') -c Release -o $newer "-p:VersionPrefix=$version" "-p:BuildNumber=$newerBuild" --nologo -v quiet | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The newer Player did not build.' }
$made = & (Join-Path $project 'tools\Make-PlayerPackage.ps1') -PlayerDir $newer -OutputDir (Join-Path $WorkDir 'package')
$zip = Get-Item -LiteralPath ((@($made) | Where-Object { $_ -like 'PLAYER_PACKAGE=*' } | Select-Object -First 1) -replace '^PLAYER_PACKAGE=', '')
$site = Join-Path $WorkDir 'site'
$download = Join-Path $site 'download'
New-Item -ItemType Directory -Force -Path $download | Out-Null
Copy-Item -LiteralPath $zip.FullName -Destination $download
$sha = (Get-FileHash -LiteralPath $zip.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
function Write-Manifest([int]$build, [string]$file, [string]$hash, [long]$size) {
    $m = [ordered]@{ version = $version; build = $build; file = $file; sha256 = $hash; size = $size; published = (Get-Date -Format 'yyyy-MM-dd') }
    [IO.File]::WriteAllText((Join-Path $site 'player-update.json'), ($m | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
}

# The stand-in site: files from $site, on a free loopback port.
$probe = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0)
$probe.Start(); $port = $probe.LocalEndpoint.Port; $probe.Stop()
$server = Start-Job -ArgumentList $site, $port -ScriptBlock {
    param($root, $port)
    $listener = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $port)
    $listener.Start()
    $inside = [IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
    try {
    while ($true) {
        # Stop-Job cannot interrupt a blocking native AcceptTcpClient call.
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
                $type = if ($file.EndsWith('.json')) { 'application/json' } else { 'application/zip' }
            }
            else { $body = [Text.Encoding]::ASCII.GetBytes('not found'); $status = '404 Not Found'; $type = 'text/plain' }
            $interrupt = $path.StartsWith('download\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath (Join-Path $root 'interrupt-next'))
            if ($interrupt) { Remove-Item -LiteralPath (Join-Path $root 'interrupt-next') }
            $declaredLength = if ($interrupt) { $body.Length + 4096 } else { $body.Length }
            $head = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 $status`r`nContent-Type: $type`r`nContent-Length: $declaredLength`r`nConnection: close`r`n`r`n")
            $stream.Write($head, 0, $head.Length); $stream.Write($body, 0, $body.Length); $stream.Flush()
        }
        catch { }
        finally { $client.Close() }
    }
    } finally { $listener.Stop() }
}
$savedManifest = $env:MODAC2_PLAYER_UPDATE_URL
$windowed = @(); $targets = @()
try {
    $deadline = (Get-Date).AddSeconds(20); $up = $false
    do {
        Start-Sleep -Milliseconds 200
        try { $c = New-Object Net.Sockets.TcpClient; $c.Connect([Net.IPAddress]::Loopback, $port); $c.Close(); $up = $true } catch { }
    } until ($up -or (Get-Date) -gt $deadline)
    if (-not $up) { throw "The stand-in site did not start: $(Receive-Job $server 2>&1)" }
    $env:MODAC2_PLAYER_UPDATE_URL = "http://127.0.0.1:$port/player-update.json"

    function New-Installed([string]$name) {
        $folder = Join-Path $WorkDir $name
        New-Item -ItemType Directory -Path $folder | Out-Null
        Get-ChildItem -LiteralPath $PlayerDir -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $folder }
        $folder
    }
    function Get-Version([string]$folder) { (Get-Item -LiteralPath (Join-Path $folder $exeName)).VersionInfo.FileVersion }
    function Invoke-Update([string]$folder, [string]$data, [string]$name) {
        $report = Join-Path $WorkDir "$name.txt"
        $info = New-Object Diagnostics.ProcessStartInfo
        $info.FileName = Join-Path $folder $exeName; $info.UseShellExecute = $false; $info.CreateNoWindow = $true
        $info.Arguments = "--update --data `"$data`" --report `"$report`""
        $p = [Diagnostics.Process]::Start($info)
        if (-not $p.WaitForExit(120000)) { Stop-Process -Id $p.Id -Force; throw "The update ($name) did not finish." }
        $text = if (Test-Path -LiteralPath $report) { (Get-Content -LiteralPath $report) -join ' ' } else { '' }
        [pscustomobject]@{ Code = $p.ExitCode; Text = $text }
    }
    $a = New-Installed 'installed-a'
    $dataA = Join-Path $WorkDir 'data-a'
    New-Item -ItemType Directory -Force -Path $dataA | Out-Null
    $profile = Join-Path $dataA 'profile.json'
    $profileFixture = '{"Account":"preserved-test-account","World":"www.mod-ac2.net","GameFolder":"retail-client","Salt":"fixture","Sealed":"fixture","Created":"2026-12-03T00:00:00Z"}'
    [IO.File]::WriteAllText($profile, $profileFixture, (New-Object Text.UTF8Encoding($false)))
    $profileHash = (Get-FileHash -LiteralPath $profile -Algorithm SHA256).Hash
    function Downloads { @(Get-ChildItem -LiteralPath $dataA -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '*.zip*' -or $_.Name -eq 'escaped.txt' }) }

    # Refused: an older Player published.
    Write-Manifest 1 "MOD-AC2S-Player-$version-build1.zip" $sha $zip.Length
    $r = Invoke-Update $a $dataA 'older'
    Check ($r.Code -eq 10 -and (Get-Version $a) -eq $installedVersion -and (Downloads).Count -eq 0) "an older Player published at the site is left alone ($($r.Text))"

    # Refused: a download whose SHA-256 is not the site's.
    Write-Manifest $newerBuild $zip.Name ('0' * 64) $zip.Length
    $r = Invoke-Update $a $dataA 'wrong-sha'
    Check ($r.Code -eq 20 -and $r.Text -match 'SHA-256' -and (Get-Version $a) -eq $installedVersion -and (Downloads).Count -eq 0) "a download that does not match the site's SHA-256 is discarded and nothing changes ($($r.Text))"

    # Interrupted response: the server advertises the full zip size but disconnects after sending a short prefix.
    New-Item -ItemType File -Path (Join-Path $site 'interrupt-next') | Out-Null
    Write-Manifest $newerBuild $zip.Name $sha $zip.Length
    $r = Invoke-Update $a $dataA 'interrupted'
    $partial = Join-Path (Join-Path $dataA 'updates') ($zip.Name + '.part')
    $profileUnchanged = (Get-FileHash -LiteralPath $profile -Algorithm SHA256).Hash -eq $profileHash
    Check ($r.Code -eq 20 -and (Get-Version $a) -eq $installedVersion -and $profileUnchanged -and -not (Test-Path -LiteralPath $partial)) "an interrupted download leaves the working Player and saved account setup untouched and removes the partial file ($($r.Text))"

    # Refused: a package whose program is not the version the site gives.
    $liar = "MOD-AC2S-Player-$version-build$($newerBuild + 1).zip"
    Copy-Item -LiteralPath $zip.FullName -Destination (Join-Path $download $liar)
    Write-Manifest ($newerBuild + 1) $liar $sha $zip.Length
    $r = Invoke-Update $a $dataA 'wrong-version'
    Check ($r.Code -eq 20 -and $r.Text -match "not $([regex]::Escape("$version.$($newerBuild + 1)"))" -and (Get-Version $a) -eq $installedVersion) "a package whose program is not the version the site gives is refused ($($r.Text))"

    # Refused: a package with a path that leads out of its folder.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $evilName = "MOD-AC2S-Player-$version-build$($newerBuild + 2).zip"
    $evil = Join-Path $download $evilName
    $archive = [IO.Compression.ZipFile]::Open($evil, 'Create')
    try {
        Get-ChildItem -LiteralPath $newer -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $_.Name) }
        $entry = $archive.CreateEntry('../escaped.txt'); $w = New-Object IO.StreamWriter($entry.Open()); $w.Write('out of the package'); $w.Dispose()
    }
    finally { $archive.Dispose() }
    Write-Manifest ($newerBuild + 2) $evilName (Get-FileHash -LiteralPath $evil -Algorithm SHA256).Hash.ToLowerInvariant() (Get-Item -LiteralPath $evil).Length
    $r = Invoke-Update $a $dataA 'escape'
    Check ($r.Code -eq 20 -and $r.Text -match 'outside its folder' -and (Get-Version $a) -eq $installedVersion -and -not (Test-Path -LiteralPath (Join-Path $dataA 'updates\escaped.txt'))) "a package with a path leading out of its folder is refused before anything is unpacked ($($r.Text))"

    # Fail while applying after earlier package files have begun to replace the installation; every original file must be restored.
    $lockedEntry = $null
    $lockedPath = $null
    $lockedFile = $null
    $beforeFiles = @{}
    Get-ChildItem -LiteralPath $a -File | ForEach-Object { $beforeFiles[$_.Name] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    $packageArchive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
    # The last of the package's files that the installed copy has (0.5.6: since 0.5.4 the package ends with the installer's files, which a copy
    # made from the Player's folder does not hold).
    try { $lockedEntry = $packageArchive.Entries | Where-Object { $_.Name -and (Test-Path -LiteralPath (Join-Path $a ($_.FullName -replace '/', '\'))) } | Select-Object -Last 1 }
    finally { $packageArchive.Dispose() }
    $lockedPath = Join-Path $a ($lockedEntry.FullName -replace '/', '\')
    $lockedFile = [IO.File]::Open($lockedPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
    try {
        Write-Manifest $newerBuild $zip.Name $sha $zip.Length
        $r = Invoke-Update $a $dataA 'apply-rollback'
    }
    finally { $lockedFile.Dispose() }
    $afterFiles = @{}
    Get-ChildItem -LiteralPath $a -File | ForEach-Object { $afterFiles[$_.Name] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    $beforeFileRows = @($beforeFiles.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Value)" })
    $afterFileRows = @($afterFiles.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Value)" })
    $fileDifferences = @(Compare-Object -ReferenceObject $beforeFileRows -DifferenceObject $afterFileRows)
    $filesRestored = $fileDifferences.Count -eq 0
    $profileUnchanged = (Get-FileHash -LiteralPath $profile -Algorithm SHA256).Hash -eq $profileHash
    Check ($r.Code -eq 20 -and (Get-Version $a) -eq $installedVersion -and $filesRestored -and $profileUnchanged) "a replacement failure restores the working Player files and preserves the saved account setup ($($r.Text))"

    # Taken: the newer Player, headless.
    Write-Manifest $newerBuild $zip.Name $sha $zip.Length
    $r = Invoke-Update $a $dataA 'update'
    $aside = @(Get-ChildItem -LiteralPath $a -Filter '*.old' -File)
    $profileUnchanged = (Get-FileHash -LiteralPath $profile -Algorithm SHA256).Hash -eq $profileHash
    Check ($r.Code -eq 0 -and (Get-Version $a) -eq $newerVersion -and $aside.Count -ge 3 -and $profileUnchanged) "the installed Player updates itself to $newerVersion ($($r.Text)); its files change while the saved account setup remains untouched"
    Check ((Test-Path -LiteralPath (Join-Path $a 'PLAYER-APP.md')) -and (Test-Path -LiteralPath (Join-Path $a 'AC2RE-LICENSE.txt'))) 'the package''s other files (its guide, the library''s licence) are put in place too'
    $r = Invoke-Update $a $dataA 'again'
    $left = @(Get-ChildItem -LiteralPath $a -Filter '*.old' -File)
    $stages = @(Get-ChildItem -LiteralPath (Join-Path $dataA 'updates') -Directory -ErrorAction SilentlyContinue)
    Check ($r.Code -eq 10 -and $left.Count -eq 0 -and $stages.Count -eq 0) "started again it is the newest, and what the update set aside is removed ($($r.Text); $($left.Count) set aside, $($stages.Count) staging folders left)"

    if ($HeadlessOnly) { Write-Output 'SKIP  windowed updater restart (headless checks only)' }
    else {
    # Taken: through the Player's window, started minimised.
    $b = New-Installed 'installed-b'
    $dataB = Join-Path $WorkDir 'data-b'
    $target = Join-Path $b $exeName; $targets += $target
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $target; $info.UseShellExecute = $true; $info.WindowStyle = 'Minimized'
    $info.Arguments = "--data `"$dataB`""
    $first = [Diagnostics.Process]::Start($info)
    $windowed += $first
    $deadline = (Get-Date).AddSeconds(90); $second = $null
    do {
        Start-Sleep -Milliseconds 500
        $second = @(Get-CimInstance Win32_Process -Filter "Name = '$exeName'" | Where-Object { $_.ExecutablePath -eq $target -and $_.CommandLine -match "--updated $($first.Id)" }) | Select-Object -First 1
    } until ($second -or (Get-Date) -gt $deadline)
    if ($second) { try { $windowed += [Diagnostics.Process]::GetProcessById([int]$second.ProcessId) } catch { } }
    $firstGone = $first.WaitForExit(20000)
    $deadline = (Get-Date).AddSeconds(30)
    do { Start-Sleep -Milliseconds 500; $leftB = @(Get-ChildItem -LiteralPath $b -Filter '*.old' -File) } until ($leftB.Count -eq 0 -or (Get-Date) -gt $deadline)
    Check ($null -ne $second -and $firstGone -and (Get-Version $b) -eq $newerVersion -and $second.CommandLine -match '--data') "through its window the Player downloads $newerVersion, puts it in place and starts it in its own place (process $($first.Id) -> $(if ($second) { $second.ProcessId } else { 'none' }))"
    Check ($leftB.Count -eq 0) "the new version removes what the update set aside once the old one has closed ($($leftB.Count) left)"

    # Taken: through the Update button (0.4.88). The start-up check is off (--no-update), and the button is pressed as the window is shown (--press-update), which is what a
    # click does: the Player downloads the newer one, puts it in place and starts it, which is not told to press the button again.
    $c = New-Installed 'installed-c'
    $dataC = Join-Path $WorkDir 'data-c'
    $targetC = Join-Path $c $exeName; $targets += $targetC
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $targetC; $info.UseShellExecute = $true; $info.WindowStyle = 'Minimized'
    $info.Arguments = "--data `"$dataC`" --no-update --press-update"
    $firstC = [Diagnostics.Process]::Start($info)
    $windowed += $firstC
    $deadline = (Get-Date).AddSeconds(90); $secondC = $null
    do {
        Start-Sleep -Milliseconds 500
        $secondC = @(Get-CimInstance Win32_Process -Filter "Name = '$exeName'" | Where-Object { $_.ExecutablePath -eq $targetC -and $_.CommandLine -match "--updated $($firstC.Id)" }) | Select-Object -First 1
    } until ($secondC -or (Get-Date) -gt $deadline)
    if ($secondC) { try { $windowed += [Diagnostics.Process]::GetProcessById([int]$secondC.ProcessId) } catch { } }
    $firstCGone = $firstC.WaitForExit(20000)
    Check ($null -ne $secondC -and $firstCGone -and (Get-Version $c) -eq $newerVersion -and $secondC.CommandLine -match '--no-update' -and $secondC.CommandLine -notmatch '--press-update') "through its Update button the Player downloads $newerVersion, puts it in place and starts it, without pressing the button again (process $($firstC.Id) -> $(if ($secondC) { $secondC.ProcessId } else { 'none' }))"

    # Nothing to take: the button on the newest Player says so, and the Player stays as it is (no new program started, nothing changed).
    $d = New-Installed 'installed-d'
    $dataD = Join-Path $WorkDir 'data-d'
    $targetD = Join-Path $d $exeName; $targets += $targetD
    $installedBuild = [int]$parts[3]
    Write-Manifest $installedBuild "MOD-AC2S-Player-$version-build$installedBuild.zip" $sha 1000
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $targetD; $info.UseShellExecute = $true; $info.WindowStyle = 'Minimized'
    $info.Arguments = "--data `"$dataD`" --no-update --press-update"
    $firstD = [Diagnostics.Process]::Start($info)
    $windowed += $firstD
    Start-Sleep -Seconds 12
    $spawned = @(Get-CimInstance Win32_Process -Filter "Name = '$exeName'" | Where-Object { $_.ExecutablePath -eq $targetD -and $_.CommandLine -match '--updated' })
    $asideD = @(Get-ChildItem -LiteralPath $d -Filter '*.old' -File)
    Check (-not $firstD.HasExited -and $spawned.Count -eq 0 -and $asideD.Count -eq 0 -and (Get-Version $d) -eq $installedVersion) "the Update button on the newest Player changes nothing and starts nothing ($($spawned.Count) new programs, $($asideD.Count) files set aside)"
    }
}
finally {
    # Only the copies this test started, from its own folder.
    foreach ($p in $windowed) { try { if (-not $p.HasExited -and $targets -contains $p.MainModule.FileName) { $p.Kill(); [void]$p.WaitForExit(5000) } } catch { } }
    $env:MODAC2_PLAYER_UPDATE_URL = $savedManifest
    Stop-Job $server -ErrorAction SilentlyContinue; Remove-Job $server -Force -ErrorAction SilentlyContinue
}
Write-Output ($(if ($failed -eq 0) { 'ALL PLAYER UPDATE CHECKS PASSED' } else { "$failed FAILED" }))
exit $failed

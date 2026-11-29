# Makes room in dist\ for a build while MOD-AC2S is running.
# A running program's files cannot be overwritten, but they can be renamed: any program or library in dist that is in
# use is renamed to <name>.old, the running copy carries on from it, and the build writes fresh files beside it.
# build.cmd deletes the .old files afterwards (the ones still in use go on the next build).
$dist = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist'
if (-not (Test-Path $dist)) { return }

# Earlier leftovers that are no longer in use.
Get-ChildItem $dist -Recurse -File -Filter '*.old' -ErrorAction SilentlyContinue | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { }
}

foreach ($file in Get-ChildItem $dist -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.exe', '.dll' }) {
    try {
        $stream = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $stream.Close()
    } catch {
        $aside = $file.FullName + '.old'
        if (Test-Path $aside) { $aside = $file.FullName + '.' + [Guid]::NewGuid().ToString('N').Substring(0, 6) + '.old' }
        Rename-Item -LiteralPath $file.FullName -NewName (Split-Path -Leaf $aside)
        Write-Output "In use, set aside: $($file.Name) -> $(Split-Path -Leaf $aside)"
    }
}

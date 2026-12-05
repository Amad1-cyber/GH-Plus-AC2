param(
    # The host's finished Grade 7 copy: where the d3d8to9 and ReShade DLLs and the shaders are taken from (each checked against its graphics-layer.json).
    [string]$Client = '',
    # Where the pack and its manifest go (default: release\ next to this folder).
    [string]$OutputDir = '',
    # The pack's number. Raise it when the pack's content changes in a way a Player must notice; the file is MOD-AC2S-Grade7-Layer-<N>.zip.
    [int]$Pack = 1,
    # Fetch every file listed as "external" from its author's repository again and compare it with the SHA-256 written here (needs the internet).
    [switch]$VerifyUpstream
)
# Makes the Grade 7 graphics layer pack that www.mod-ac2.net publishes beside the Player (0.4.90): the part of Remastery Grade 7 that is legal to hand
# out. The Grade 7 folder itself (2.2 GB) is almost all the 2002 game's own data and is never published; the Player makes it on the player's PC from
# the player's installed game. What goes in the pack: d3d8to9's d3d8.dll (BSD-2) and ReShade's d3d9.dll (BSD-3) as the host's copy has them, ReShade's two
# settings files and the mask picture as tools\Install-GraphicsLayer.ps1 -Grade 7 writes them (run here on an empty stand-in folder, so the text is the
# script's own, not a live copy that ReShade has since rewritten with this PC's paths), the shaders whose licence lets them be passed on (CC0, MIT, the
# permission notice in the file), and the licences. The shaders without such a licence (qUINT, UIMask, ReShadeUI) are NOT in the pack: grade7-layer.json
# names where their authors publish them (a fixed commit on raw.githubusercontent.com) and the SHA-256 each must have; the Player fetches them there.
# See third_party\graphics-layer\THIRD-PARTY-NOTICES.txt.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($Client -eq '') { $Client = Join-Path $env:LOCALAPPDATA 'MOD-AC2S\Remaster-Grade7-Client-1.0.00' }
if ($OutputDir -eq '') { $OutputDir = Join-Path $project 'release' }
$Client = (Resolve-Path -LiteralPath $Client).Path
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

function Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

function LayerPath([string]$relative) {
    $path = Join-Path $Client $relative
    # Turning off the layer parks its two DLLs beside the live names (player\Grade7.cs).
    if ($relative -in 'd3d8.dll', 'd3d9.dll' -and -not (Test-Path -LiteralPath $path) -and (Test-Path -LiteralPath "$path.off")) {
        return "$path.off"
    }
    return $path
}

# Fetched from the authors, not handed out (each file's author gives no licence to pass it on). Commit and hash are fixed.
$qUINT = '98fed77b26669202027f575a6d8f590426c21ebd'
$reshadeShaders = 'fd0022170615ce0d8162d219bff07232fa6dd84f'
$external = @(
    @{ Name = 'qUINT_bloom.fx'; Repo = 'martymcmodding/qUINT'; Commit = $qUINT; Path = 'Shaders/qUINT_bloom.fx'; Sha256 = '8973665f7db55018bc1c0585bc1aa569c25c916e2012be255835c200cb102d8e'; Size = 15802 }
    @{ Name = 'qUINT_common.fxh'; Repo = 'martymcmodding/qUINT'; Commit = $qUINT; Path = 'Shaders/qUINT_common.fxh'; Sha256 = '30cf03a1869e33e9b92f09f79ac9217c001472d014ab91ef3e87e0d41e3f55ec'; Size = 7053 }
    @{ Name = 'qUINT_dof.fx'; Repo = 'martymcmodding/qUINT'; Commit = $qUINT; Path = 'Shaders/qUINT_dof.fx'; Sha256 = '460e52412b70b96bfe2adf6ad058733b2504fa450cf2a3f2db391611642dd7a1'; Size = 25663 }
    @{ Name = 'qUINT_lightroom.fx'; Repo = 'martymcmodding/qUINT'; Commit = $qUINT; Path = 'Shaders/qUINT_lightroom.fx'; Sha256 = '99a0d6ffadca4ab8af74415580a1810dc9d28031ddac942936137ea2c114c53c'; Size = 31564 }
    @{ Name = 'qUINT_mxao.fx'; Repo = 'martymcmodding/qUINT'; Commit = $qUINT; Path = 'Shaders/qUINT_mxao.fx'; Sha256 = 'fdd84443706a92753ac255d9912ceb5f8e03a4bba88ddfb06a85b5654a9590e1'; Size = 26449 }
    @{ Name = 'UIMask.fx'; Repo = 'crosire/reshade-shaders'; Commit = $reshadeShaders; Path = 'Shaders/UIMask.fx'; Sha256 = '6d4956102ec8813ed6229b6f3124c4be289d154135b79eea4c28994888c3e9e3'; Size = 8169 }
    @{ Name = 'ReShadeUI.fxh'; Repo = 'crosire/reshade-shaders'; Commit = $reshadeShaders; Path = 'Shaders/ReShadeUI.fxh'; Sha256 = '78adf672df47460297eb9fe6dd238d2aafa24510b52b84feb1a745dff70eb901'; Size = 9930 }
)
# In the pack: what its licence allows to be passed on (the licence text or the file's own notice travels with it).
$shipped = @('d3d8.dll', 'd3d9.dll', 'ReShade.ini', 'ReShadePreset.ini', 'reshade-shaders\Textures\UIMask.png',
    'reshade-shaders\Shaders\ReShade.fxh', 'reshade-shaders\Shaders\FakeMotionBlur.fx',
    'reshade-shaders\Shaders\SweetFX\SMAA.fx', 'reshade-shaders\Shaders\SweetFX\SMAA.fxh', 'reshade-shaders\Shaders\SweetFX\CAS.fx',
    # SMAA's two precomputed lookup pictures (the SMAA distribution's own, MIT as SMAA.fxh's header says): SMAA.fx cannot run without them
    # (the real game's ReShade log said "AreaTex.png ... was not found" when the first pack left them out).
    'reshade-shaders\Textures\SweetFX\AreaTex.png', 'reshade-shaders\Textures\SweetFX\SearchTex.png')

# 1. The host's copy is what its manifest says (the DLLs and shaders are taken from it).
$manifestPath = Join-Path $Client 'graphics-layer.json'
if (-not (Test-Path $manifestPath)) { throw "No graphics-layer.json in ${Client}: this is not an equipped Grade 7 copy." }
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
foreach ($file in $manifest.files) {
    # (ReShade rewrites its two settings files while it runs, and a player may change them: they are not held to the install-time hash.)
    if ($file.path -in 'ReShade.ini', 'ReShadePreset.ini') { continue }
    $path = LayerPath $file.path
    if (-not (Test-Path -LiteralPath $path)) { throw "$($file.path) is missing from ${Client}." }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $file.sha256) { throw "$($file.path) in $Client is not what graphics-layer.json recorded." }
}
foreach ($item in $external) {
    $path = Join-Path $Client "reshade-shaders\Shaders\$($item.Name)"
    if ((Sha256 $path) -ne $item.Sha256) { throw "$($item.Name) in $Client is not the version pinned here (SHA-256 $($item.Sha256))." }
}

# 2. ReShade's settings and the mask, written by the install script itself on an empty stand-in folder.
$stand = Join-Path ([IO.Path]::GetTempPath()) ('grade7-pack-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stand | Out-Null
try {
    [IO.File]::WriteAllBytes((Join-Path $stand 'ac2client.exe'), [byte[]]@())
    $null = & (Join-Path $PSScriptRoot 'Install-GraphicsLayer.ps1') -Client $stand -Grade 7 -D3D8to9Dll (LayerPath 'd3d8.dll') -ReShadeDll (LayerPath 'd3d9.dll') -ShaderPackages @((Join-Path $Client 'reshade-shaders'))
    foreach ($ini in 'ReShade.ini', 'ReShadePreset.ini') {
        if ((Get-Content (Join-Path $stand $ini) -Raw) -match '(?i)[A-Z]:\\Users\\') { throw "$ini names a folder of this PC." }
    }
    if ((Get-Content (Join-Path $stand 'ReShadePreset.ini') -Raw) -notmatch 'LIGHTROOM_GLOBAL_SHADOWS_CURVE=0\.120000') { throw 'The preset does not have the Grade 7 lifted shadows.' }

    # 2b. Nothing the layer uses is missing: every effect the preset turns on, every file a shader includes and every picture it loads (the real game's
    # ReShade log said "AreaTex.png ... was not found" when the first pack left SMAA's two pictures out) is in the pack or fetched by the Player.
    $have = @{}
    foreach ($relative in $shipped) { $have[(Split-Path $relative -Leaf).ToLowerInvariant()] = Join-Path $stand $relative }
    foreach ($item in $external) { $have[$item.Name.ToLowerInvariant()] = Join-Path $Client "reshade-shaders\Shaders\$($item.Name)" }
    $missing = New-Object Collections.Generic.List[string]
    $presetText = Get-Content (Join-Path $stand 'ReShadePreset.ini') -Raw
    foreach ($m in [regex]::Matches($presetText, '(?m)^Techniques=(.*)$')) {
        foreach ($technique in $m.Groups[1].Value.Split(',', [StringSplitOptions]::RemoveEmptyEntries)) {
            $file = $technique.Split('@')[-1].Trim().ToLowerInvariant()
            if (-not $have.ContainsKey($file)) { $missing.Add("the preset turns on $technique, but $file is not in the layer") }
        }
    }
    foreach ($name in @($have.Keys | Where-Object { $_ -match '\.fxh?$' })) {
        $text = Get-Content -LiteralPath $have[$name] -Raw
        foreach ($m in [regex]::Matches($text, '(?m)^\s*#include\s+"([^"]+)"')) {
            $wanted = (Split-Path $m.Groups[1].Value -Leaf).ToLowerInvariant()
            if (-not $have.ContainsKey($wanted)) { $missing.Add("$name includes $wanted, which is not in the layer") }
        }
        # (a texture's source = "file.png"; a uniform's source = "frametime" is ReShade's own value, not a picture)
        foreach ($m in [regex]::Matches($text, '(?m)^\s*texture\w*\s+\w+\s*<[^>]*?\bsource\s*=\s*"([^"]+)"')) {
            $wanted = (Split-Path $m.Groups[1].Value -Leaf).ToLowerInvariant()
            if (-not $have.ContainsKey($wanted)) { $missing.Add("$name loads the picture $wanted, which is not in the layer") }
        }
    }
    if ($missing.Count -gt 0) { throw "The layer is incomplete: $($missing -join '; ')" }

    # 3. The pack: the files, the licences, in a fixed order with fixed times (the same input makes the same zip).
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $zipName = "MOD-AC2S-Grade7-Layer-$Pack.zip"
    $zipPath = Join-Path $OutputDir $zipName
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    $licences = Join-Path $project 'third_party\graphics-layer'
    $entries = [ordered]@{}
    foreach ($relative in $shipped) { $entries[$relative.Replace('\', '/')] = Join-Path $stand $relative }
    foreach ($license in 'd3d8to9-LICENSE.txt', 'ReShade-LICENSE.txt', 'SweetFX-LICENSE.txt') { $entries["graphics-layer-licenses/$license"] = Join-Path $licences "LICENSES\$license" }
    $entries['graphics-layer-licenses/THIRD-PARTY-NOTICES.txt'] = Join-Path $licences 'THIRD-PARTY-NOTICES.txt'
    $archive = [IO.Compression.ZipFile]::Open($zipPath, 'Create')
    try {
        foreach ($name in $entries.Keys) {
            if (-not (Test-Path -LiteralPath $entries[$name])) { throw "$name has no source file ($($entries[$name]))." }
            $entry = $archive.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2026, 12, 2, 0, 0, 0, [TimeSpan]::Zero)
            $in = [IO.File]::OpenRead($entries[$name]); $out = $entry.Open()
            try { $in.CopyTo($out) } finally { $out.Dispose(); $in.Dispose() }
        }
    }
    finally { $archive.Dispose() }
}
finally { Remove-Item $stand -Recurse -Force -ErrorAction SilentlyContinue }

# 4. What the Player reads (player\Grade7.cs): the pack, and the files to fetch from the authors.
$layer = [ordered]@{
    pack = $Pack; file = $zipName; sha256 = (Sha256 $zipPath); size = (Get-Item $zipPath).Length; published = (Get-Date -Format 'yyyy-MM-dd')
    external = @($external | ForEach-Object {
        [ordered]@{ path = "reshade-shaders/Shaders/$($_.Name)"; url = "https://raw.githubusercontent.com/$($_.Repo)/$($_.Commit)/$($_.Path)"; sha256 = $_.Sha256; size = $_.Size
            source = "$($_.Repo) at $($_.Commit.Substring(0, 10))" } })
}
$json = $layer | ConvertTo-Json -Depth 4
$manifestOut = Join-Path $OutputDir 'grade7-layer.json'
[IO.File]::WriteAllText($manifestOut, $json, (New-Object Text.UTF8Encoding($false)))

if ($VerifyUpstream) {
    foreach ($item in $layer.external) {
        $temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $item.url -OutFile $temp -TimeoutSec 60
            if ((Sha256 $temp) -ne $item.sha256) { throw "$($item.path): upstream bytes are not the pinned SHA-256." }
            "upstream ok: $($item.path)"
        }
        finally { Remove-Item $temp -Force -ErrorAction SilentlyContinue }
    }
}
"Grade 7 graphics layer pack ${Pack}: $zipPath ($([Math]::Round((Get-Item $zipPath).Length / 1KB)) KB, SHA-256 $($layer.sha256)); $($entries.Count) files, $($external.Count) fetched from their authors."
"GRADE7_PACK=$zipPath"
"GRADE7_MANIFEST=$manifestOut"

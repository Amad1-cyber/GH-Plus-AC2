param(
    # The remastered client copy to equip (never the installed game: that stays the classic original).
    [Parameter(Mandatory)][string]$Client,
    # What draws the game's Direct3D 8 on a modern API. 'd3d8to9' (default since 1 December 2026): crosire's open-source d3d8to9
    # (BSD-2), one d3d8.dll that turns the game's Direct3D 8 calls into Direct3D 9, with ReShade on that as d3d9.dll. 'dgVoodoo2':
    # dgVoodoo2's D3D8.dll (Direct3D 11) with ReShade as dxgi.dll, kept for a PC whose antivirus lets it be; Microsoft Defender's
    # cloud rules quarantined its D3D8.dll here as Trojan:Win32/Posilod.CA!cl on 1 December 2026, and the game then stopped with
    # "Could not initialize Direct3D".
    [ValidateSet('d3d8to9', 'dgVoodoo2')][string]$Wrapper = 'd3d8to9',
    # d3d8to9's d3d8.dll (github.com/crosire/d3d8to9/releases, v1.16.0) and the SHA-256 it must have (GitHub's digest of that asset).
    [string]$D3D8to9Dll = '',
    [string]$D3D8to9Sha256 = '122928CFE225C25D30DECF7184A5D37E490CECF3B58256BA3206C7E1853F8AB8',
    # dgVoodoo2's unpacked release folder (MS\x86\D3D8.dll, dgVoodoo.conf, dgVoodooCpl.exe): only for -Wrapper dgVoodoo2.
    [string]$DgVoodoo = '',
    # ReShade's 32-bit DLL (ReShade32.dll from the official setup).
    [string]$ReShadeDll = '',
    # The unpacked shader packages: crosire/reshade-shaders (slim: ReShade.fxh), CeeJayDK/SweetFX, martymcmodding/qUINT.
    [string[]]$ShaderPackages = @(),
    # Single effects taken from other packages (Grade 4: reshade-shaders' legacy FakeMotionBlur.fx), copied beside the rest.
    [string[]]$ExtraShaders = @(),
    # The effects' grade: 3 (anti-aliasing, ambient occlusion, bloom, sharpening, vibrance, tone mapping) or 4 (Grade 3's, with
    # eye adaptation, depth of field for the far distance, motion blur and colour grading; the HUD kept clear of the blur).
    # 7: Grade 4's with the shadows lifted a little (a dark place, a figure in the dark, keeps its shapes: your "solve inventory in dark places").
    [ValidateSet(3, 4, 7)][int]$Grade = 4,
    # Takes the layer out again: every file this script put in the copy, as its manifest lists them.
    [switch]$Remove
)
# Remastery's modern graphics layer for the 2002 Direct3D 8 client (1.0.00 continuation; first "dgVoodoo2 + ReShade", since
# 1 December 2026 "d3d8to9 + ReShade" because Microsoft Defender quarantined dgVoodoo2's D3D8.dll):
#   -Wrapper d3d8to9: d3d8to9's d3d8.dll beside ac2client.exe turns the game's Direct3D 8 into Direct3D 9, and ReShade (as d3d9.dll,
#   on that Direct3D 9) adds the effects below. Anisotropic filtering and cloud shadows are the game's own options (a Grade 6 copy
#   has them switched on at Play: ui\GamePreferences.cs).
#   -Wrapper dgVoodoo2: dgVoodoo2's D3D8.dll runs the game on Direct3D 11: 16x anisotropic filtering, modern and widescreen
#   resolutions in the game's own list, no vsync or frame cap, no watermark, more video memory reported for Grade 3 textures;
#   ReShade (as dxgi.dll, on that Direct3D 11) adds the effects.
#   The effects: SMAA anti-aliasing, ambient occlusion (MXAO), bloom, sharpening (CAS), vibrance and tone mapping.
#   Scroll Lock turns the effects off and on (classic look); Home opens ReShade's own settings.
# Anti-aliasing is ReShade's SMAA, not forced MSAA: MSAA hides the depth buffer the ambient occlusion reads.
# Every file is listed with its SHA-256 in graphics-layer.json; -Remove takes exactly those out, leaving the copy as it was.
$ErrorActionPreference = 'Stop'
$Client = (Resolve-Path -LiteralPath $Client).Path
if (-not (Test-Path (Join-Path $Client 'ac2client.exe'))) { throw "No ac2client.exe in $Client." }
if ($Client -like "${env:ProgramFiles(x86)}*" -or $Client -like "$env:ProgramFiles*") { throw 'Equip a remastered copy, not the installed game.' }
$manifestPath = Join-Path $Client 'graphics-layer.json'

if ($Remove) {
    if (-not (Test-Path $manifestPath)) { 'No graphics layer in this copy.'; return }
    $manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json
    foreach ($file in $manifest.files) { $path = Join-Path $Client $file.path; if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
    foreach ($folder in @('reshade-shaders')) { $path = Join-Path $Client $folder; if (Test-Path $path) { Remove-Item $path -Recurse -Force } }
    Remove-Item $manifestPath -Force
    'The graphics layer is out: the copy draws through Windows'' own Direct3D 8 again.'; return
}

# ReShade's file name is the API it sits on: d3d9.dll over d3d8to9's Direct3D 9, dxgi.dll over dgVoodoo2's Direct3D 11.
$reshadeName = if ($Wrapper -eq 'd3d8to9') { 'd3d9.dll' } else { 'dxgi.dll' }
foreach ($taken in 'D3D8.dll', $reshadeName) {
    $path = Join-Path $Client $taken
    if ((Test-Path $path) -and -not (Test-Path $manifestPath)) { throw "$taken is already in $Client and was not put there by this script." }
}
if ($Wrapper -eq 'd3d8to9') {
    if (-not (Test-Path -LiteralPath $D3D8to9Dll)) { throw "Missing: $D3D8to9Dll (d3d8to9's d3d8.dll)" }
    # Never put an unchecked DLL beside the game: it must be exactly the release the hash names.
    if ((Get-FileHash -LiteralPath $D3D8to9Dll -Algorithm SHA256).Hash -ne $D3D8to9Sha256) { throw "$D3D8to9Dll is not the d3d8to9 release this script is pinned to (SHA-256 $D3D8to9Sha256)." }
    if (-not (Test-Path -LiteralPath $ReShadeDll)) { throw "Missing: $ReShadeDll" }
}
else {
    $dgD3D8 = Join-Path $DgVoodoo 'MS\x86\D3D8.dll'
    foreach ($need in $dgD3D8, (Join-Path $DgVoodoo 'dgVoodoo.conf'), $ReShadeDll) { if (-not (Test-Path -LiteralPath $need)) { throw "Missing: $need" } }
}
$files = New-Object System.Collections.Generic.List[object]
function Put([string]$From, [string]$To) {
    $target = Join-Path $Client $To
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    Copy-Item -LiteralPath $From -Destination $target -Force
    $files.Add([ordered]@{ path = $To; sha256 = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash })
}
function Write-Text([string]$To, [string]$Text) {
    $target = Join-Path $Client $To
    [IO.File]::WriteAllText($target, $Text, (New-Object Text.UTF8Encoding($false)))
    $files.Add([ordered]@{ path = $To; sha256 = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash })
}

# The wrapper: d3d8to9 (Direct3D 8 on Direct3D 9) or dgVoodoo2 (Direct3D 8 on Direct3D 11).
if ($Wrapper -eq 'd3d8to9') { Put $D3D8to9Dll 'd3d8.dll' }
else {
Put $dgD3D8 'D3D8.dll'
Put (Join-Path $DgVoodoo 'dgVoodooCpl.exe') 'dgVoodooCpl.exe'
$conf = [IO.File]::ReadAllText((Join-Path $DgVoodoo 'dgVoodoo.conf'))
function Set-Conf([string]$Section, [string]$Key, [string]$Value) {
    # A key's line within its section only (the Glide and DirectX sections share key names).
    $pattern = "(?ms)(^\[$([regex]::Escape($Section))\][^\[]*?^)$([regex]::Escape($Key))(\s*=)[^\r\n]*"
    if (-not [regex]::IsMatch($conf, $pattern)) { throw "dgVoodoo.conf has no $Key in [$Section]." }
    $script:conf = [regex]::Replace($conf, $pattern, "`${1}$Key`${2} $Value", 1)
}
Set-Conf 'General' 'OutputAPI' 'd3d11_fl11_0'
Set-Conf 'GeneralExt' 'FPSLimit' '0'
Set-Conf 'DirectX' 'VRAM' '2048'
Set-Conf 'DirectX' 'Filtering' '16'
Set-Conf 'DirectX' 'Antialiasing' 'appdriven'
Set-Conf 'DirectX' 'ForceVerticalSync' 'false'
Set-Conf 'DirectX' 'dgVoodooWatermark' 'false'
Write-Text 'dgVoodoo.conf' $conf
}

# ReShade on Direct3D 9 (d3d8to9) or Direct3D 11 (dgVoodoo2), with the effects.
Put $ReShadeDll $reshadeName
foreach ($package in $ShaderPackages) {
    foreach ($kind in 'Shaders', 'Textures') {
        $from = Join-Path $package $kind
        if (-not (Test-Path $from)) { continue }
        Get-ChildItem $from -Recurse -File | ForEach-Object { Put $_.FullName ("reshade-shaders\$kind\" + $_.FullName.Substring($from.Length + 1)) }
    }
}
foreach ($extra in $ExtraShaders) { Put $extra ("reshade-shaders\Shaders\" + (Split-Path $extra -Leaf)) }
$needed = @('ReShade.fxh', 'SweetFX\SMAA.fx', 'SweetFX\CAS.fx', 'qUINT_mxao.fx', 'qUINT_bloom.fx')
if ($Grade -ge 4) { $needed += 'UIMask.fx', 'qUINT_dof.fx', 'qUINT_lightroom.fx', 'FakeMotionBlur.fx' }
foreach ($effect in $needed) {
    if (-not (Test-Path (Join-Path $Client "reshade-shaders\Shaders\$effect"))) { throw "Shader packages lack $effect." }
}
if ($Grade -ge 4) {
    # The HUD's mask (white: kept as drawn, before the depth of field and motion blur): the game's Compass in the top right, its
    # vitals in the top left and the chat and quickslot bar at the bottom, where the 2002 game opens them (the saved layouts'
    # own positions), with soft edges. Stretched to the screen, so it fits any resolution.
    Add-Type -AssemblyName System.Drawing
    $small = New-Object System.Drawing.Bitmap 320, 180
    $g = [System.Drawing.Graphics]::FromImage($small)
    $g.Clear([System.Drawing.Color]::Black)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    foreach ($area in @(@(0.835, 0.025, 0.165, 0.30), @(0.0, 0.0, 0.30, 0.13), @(0.315, 0.785, 0.37, 0.19))) {
        $g.FillRectangle($white, [float]($area[0] * 320), [float]($area[1] * 180), [float]($area[2] * 320), [float]($area[3] * 180))
    }
    $g.Dispose()
    $mask = New-Object System.Drawing.Bitmap 1920, 1080
    $g = [System.Drawing.Graphics]::FromImage($mask)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($small, 0, 0, 1920, 1080)
    $g.Dispose(); $small.Dispose()
    $maskPath = Join-Path $Client 'reshade-shaders\Textures\UIMask.png'
    New-Item -ItemType Directory -Force -Path (Split-Path $maskPath) | Out-Null
    $mask.Save($maskPath, [System.Drawing.Imaging.ImageFormat]::Png); $mask.Dispose()
    $files.Add([ordered]@{ path = 'reshade-shaders\Textures\UIMask.png'; sha256 = (Get-FileHash -LiteralPath $maskPath -Algorithm SHA256).Hash })
}
Write-Text 'ReShade.ini' @"
[GENERAL]
EffectSearchPaths=.\reshade-shaders\Shaders\**
TextureSearchPaths=.\reshade-shaders\Textures\**
PresetPath=.\ReShadePreset.ini
PerformanceMode=1
NoReloadOnInit=0

[INPUT]
KeyEffects=145,0,0,0
KeyOverlay=36,0,0,0

[OVERLAY]
TutorialProgress=4
"@
# Gentle by default: the 2002 art's look, cleaner edges and contact shadows, a little light and colour.
if ($Grade -lt 4) {
Write-Text 'ReShadePreset.ini' @"
Techniques=MXAO@qUINT_mxao.fx,SMAA@SMAA.fx,Bloom@qUINT_bloom.fx,Tonemap@Tonemap.fx,Vibrance@Vibrance.fx,ContrastAdaptiveSharpen@CAS.fx
TechniqueSorting=MXAO@qUINT_mxao.fx,SMAA@SMAA.fx,Bloom@qUINT_bloom.fx,Tonemap@Tonemap.fx,Vibrance@Vibrance.fx,ContrastAdaptiveSharpen@CAS.fx

[CAS.fx]
Sharpening=0.500000

[Tonemap.fx]
Gamma=1.000000
Exposure=0.000000
Saturation=0.050000
Bleach=0.000000
Defog=0.000000

[Vibrance.fx]
Vibrance=0.150000
"@
}
else {
# Grade 4: Grade 3's anti-aliasing, ambient occlusion and sharpening, and
#   - eye adaptation: the scene's exposure follows its brightness over about a second (a dark dungeon opens up, a sunlit
#     plain settles), with a soft bloom on only the brightest light (gentle enough that white text does not glow); since 0.4.65
#     a fifth of full strength: at half, a near-black picture (a vision's opening frames) was brightened until its JPEG noise
#     showed as green blotches;
#   - colour grading (Lightroom): a touch warmer, a little more contrast and colour, deeper shadows, brighter highlights.
# Depth of field for the far distance and motion blur are ready but off (0.4.60, your "the text is dilated on remastery 4"):
# ReShade works on the finished frame, game windows included, and the 2002 game's windows have no depth of their own, so the
# far blur and the blended frames smeared any chat or examine window away from the masked default HUD places. Home opens
# ReShade, where ADOF and MotionBlur (with UIMask_Top and UIMask_Bottom round them) can be ticked on; Scroll Lock still turns
# everything off (the classic look).
Write-Text 'ReShadePreset.ini' @"
Techniques=MXAO@qUINT_mxao.fx,SMAA@SMAA.fx,Bloom@qUINT_bloom.fx,Lightroom@qUINT_lightroom.fx,ContrastAdaptiveSharpen@CAS.fx
TechniqueSorting=MXAO@qUINT_mxao.fx,SMAA@SMAA.fx,UIMask_Top@UIMask.fx,ADOF@qUINT_dof.fx,MotionBlur@FakeMotionBlur.fx,UIMask_Bottom@UIMask.fx,Bloom@qUINT_bloom.fx,Lightroom@qUINT_lightroom.fx,ContrastAdaptiveSharpen@CAS.fx

[CAS.fx]
Sharpening=0.500000

[qUINT_dof.fx]
bADOF_AutofocusEnable=0
fADOF_ManualfocusDepth=0.223600
fADOF_HyperFocus=0.400000
fADOF_NearBlurCurve=6.000000
fADOF_FarBlurCurve=1.732000
fADOF_ShapeRadius=8.000000
fADOF_RenderResolutionMult=0.500000

[FakeMotionBlur.fx]
mbRecall=0.250000
mbSoftness=1.000000

[UIMask.fx]
fMask_Intensity=1.000000

[qUINT_bloom.fx]
BLOOM_INTENSITY=0.300000
BLOOM_CURVE=3.000000
BLOOM_ADAPT_STRENGTH=0.200000
BLOOM_ADAPT_EXPOSURE=0.000000
BLOOM_ADAPT_SPEED=1.500000
BLOOM_ADAPT_MODE=0
BLOOM_TONEMAP_COMPRESSION=4.000000

[qUINT_lightroom.fx]
LIGHTROOM_GLOBAL_TEMPERATURE=0.060000
LIGHTROOM_GLOBAL_CONTRAST=0.080000
LIGHTROOM_GLOBAL_SATURATION=0.040000
LIGHTROOM_GLOBAL_VIBRANCE=0.120000
LIGHTROOM_GLOBAL_SHADOWS_CURVE=$(if ($Grade -ge 7) { '0.120000' } else { '-0.040000' })
LIGHTROOM_GLOBAL_HIGHLIGHTS_CURVE=0.040000
"@
}
[IO.File]::WriteAllText($manifestPath, ([ordered]@{
    installed = (Get-Date).ToString('s'); grade = $Grade; wrapper = $Wrapper
    wrapperSha256 = if ($Wrapper -eq 'd3d8to9') { (Get-FileHash -LiteralPath $D3D8to9Dll).Hash } else { (Get-FileHash $dgD3D8).Hash }
    reshade = (Get-FileHash -LiteralPath $ReShadeDll).Hash; files = $files } | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding($false)))
"Graphics layer ($Wrapper, Grade $Grade effects) in ${Client}: $($files.Count) files (graphics-layer.json). Scroll Lock: effects off/on. Home: ReShade's settings."

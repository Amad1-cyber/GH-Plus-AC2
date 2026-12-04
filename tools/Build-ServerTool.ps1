$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project 'dist\server-tool'
$intermediate = Join-Path $project 'tools\ServerTool\obj\publish'

# The separate output and intermediates keep the Open build out of the Kingsland runtime.
& dotnet publish (Join-Path $project 'server\MODAC2.Server.csproj') -c Release --nologo `
    --artifacts-path (Join-Path $intermediate 'engine') -p:Edition=Open -o (Join-Path $output 'server')
if ($LASTEXITCODE -ne 0) { throw 'The server tool engine build failed.' }

& dotnet publish (Join-Path $PSScriptRoot 'ServerTool\ServerTool.csproj') -c Release --nologo `
    --artifacts-path (Join-Path $intermediate 'app') -o $output
if ($LASTEXITCODE -ne 0) { throw 'The server tool app build failed.' }

# MOD-AC2 World Craft (0.5.4), the 3D world editor the tool opens on a world: the open edition, which never carries Mod-AC2's
# editor PIN (each host chooses their own).
& dotnet publish (Join-Path $PSScriptRoot 'WorldCraft\WorldCraft.csproj') -c Release --nologo `
    --artifacts-path (Join-Path $intermediate 'worldcraft') -p:Edition=Open -o (Join-Path $output 'worldcraft')
if ($LASTEXITCODE -ne 0) { throw 'The World Craft build failed.' }

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ServerTool\README.md') -Destination $output
Write-Output "Built $(Join-Path $output 'MOD-AC2Server Tool.exe')"

$ErrorActionPreference = 'Stop'
# MOD-AC2 World Craft 1 as its own download (0.5.4): the 3D editor and the server engine it reads never-started worlds and game folders
# with, both the open edition (never Mod-AC2's Kingsland password), into dist\world-craft. The site offers it beside the Player and the
# MOD-AC2Server Tool (tools\Make-WorldCraftPackage.ps1, site\deploy.ps1).
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project 'dist\world-craft'
$intermediate = Join-Path $project 'tools\WorldCraft\obj\publish-open'

& dotnet publish (Join-Path $project 'server\MODAC2.Server.csproj') -c Release --nologo `
    --artifacts-path (Join-Path $intermediate 'engine') -p:Edition=Open -o (Join-Path $output 'server')
if ($LASTEXITCODE -ne 0) { throw 'The World Craft engine build failed.' }

& dotnet publish (Join-Path $PSScriptRoot 'WorldCraft\WorldCraft.csproj') -c Release --nologo `
    --artifacts-path (Join-Path $intermediate 'editor') -p:Edition=Open -o (Join-Path $output 'worldcraft')
if ($LASTEXITCODE -ne 0) { throw 'The World Craft build failed.' }

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WorldCraft\README.md') -Destination $output
Write-Output "Built $(Join-Path $output 'worldcraft\MOD-AC2 World Craft.exe')"

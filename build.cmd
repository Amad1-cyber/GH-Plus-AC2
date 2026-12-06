@echo off
rem Builds MOD-AC2S into dist\, its server into dist\server\, Player into dist\player\ and the optional tool into dist\remaster\. The build count
rem advances when all publishes and packages succeed.
rem MOD-AC2S can stay open: files in use are renamed aside (see tools\Free-Dist.ps1) and the running copy carries on.
setlocal
cd /d "%~dp0"
rem Below normal priority for this build and everything it starts (dotnet, packaging): a game played on the same PC comes first
rem (5 December 2026: the game went "Not Responding" for moments while builds and suites ran beside it).
powershell -NoProfile -Command "try { (Get-Process -Id (Get-CimInstance Win32_Process -Filter ('ProcessId=' + $PID)).ParentProcessId).PriorityClass = 'BelowNormal' } catch { }"
set /p LAST=<build.number
set /a BUILD=LAST+1
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Free-Dist.ps1
dotnet publish server\MODAC2.Server.csproj -c Release -o dist\server -p:BuildNumber=%BUILD% --nologo
if errorlevel 1 goto failed
dotnet publish src\MODAC2.csproj -c Release -o dist -p:BuildNumber=%BUILD% --nologo
if errorlevel 1 goto failed
rem MOD-AC2S Player: the program players download (no server, no hosting); its own package is made below.
dotnet publish player\MODAC2.Player.csproj -c Release -o dist\player -p:BuildNumber=%BUILD% --nologo
if errorlevel 1 goto failed
rem The optional local remaster tool; generated game assets stay outside dist and release packages.
dotnet publish tools\Remaster\Remaster.csproj -c Release -o dist\remaster -p:BuildNumber=%BUILD% --nologo
if errorlevel 1 goto failed
rem MOD-AC2 World Craft (0.5.4): the standalone 3D world editor the launcher opens on this host's world.
dotnet publish tools\WorldCraft\WorldCraft.csproj -c Release -o dist\worldcraft -p:BuildNumber=%BUILD% --nologo
if errorlevel 1 goto failed
rem Builds before 0.4.0 named the launcher MODAC2.exe. Remove those leftovers so only MOD-AC2S.exe remains.
for %%F in (MODAC2.exe MODAC2.dll MODAC2.pdb MODAC2.deps.json MODAC2.runtimeconfig.json) do if exist "dist\%%F" del /q "dist\%%F"
rem Files set aside because they were in use go now if they are free (the rest go on the next build).
del /q "dist\*.old" "dist\server\*.old" "dist\player\*.old" "dist\worldcraft\*.old" >nul 2>&1
rem A copy for another PC, without this PC's saved characters, logs or settings: release\MOD-AC2S-<version>-build<count>.zip
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Make-Package.ps1
if errorlevel 1 goto failed
rem The players' download: release\MOD-AC2S-Player-<version>-build<count>.zip
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Make-PlayerPackage.ps1
if errorlevel 1 goto failed
rem The Grade 7 graphics layer pack the site publishes beside the Player (the part of Remastery Grade 7 that is legal to give away; the Player makes the
rem rest on the player's PC from the player's own game): release\MOD-AC2S-Grade7-Layer-<N>.zip and release\grade7-layer.json, made from this PC's Grade 7 copy.
if exist "%LOCALAPPDATA%\MOD-AC2S\Remaster-Grade7-Client-1.0.00\graphics-layer.json" (
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Make-Grade7Pack.ps1
    if errorlevel 1 goto failed
) else echo No Grade 7 copy on this PC: the graphics layer pack was not made.
>build.number echo %BUILD%
if errorlevel 1 goto failed
rem If a desktop shortcut exists, rename it for this version and build (nothing is created if there is none).
start "" /wait "dist\MOD-AC2S.exe" --update-shortcut
echo Built MOD-AC2S build %BUILD%: dist\MOD-AC2S.exe and dist\player\MOD-AC2S Player.exe
exit /b 0

:failed
echo Build failed. Build count stays at %LAST%.
exit /b 1

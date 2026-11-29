@echo off
rem Builds MOD-AC2S into dist\, its server into dist\server\, Player into dist\player\ and the optional tool into dist\remaster\. The build count
rem advances when all succeed.
rem MOD-AC2S can stay open: files in use are renamed aside (see tools\Free-Dist.ps1) and the running copy carries on.
setlocal
cd /d "%~dp0"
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
rem Builds before 0.4.0 named the launcher MODAC2.exe. Remove those leftovers so only MOD-AC2S.exe remains.
for %%F in (MODAC2.exe MODAC2.dll MODAC2.pdb MODAC2.deps.json MODAC2.runtimeconfig.json) do if exist "dist\%%F" del /q "dist\%%F"
rem Files set aside because they were in use go now if they are free (the rest go on the next build).
del /q "dist\*.old" "dist\server\*.old" "dist\player\*.old" >nul 2>&1
>build.number echo %BUILD%
rem If a desktop shortcut exists, rename it for this version and build (nothing is created if there is none).
start "" /wait "dist\MOD-AC2S.exe" --update-shortcut
rem A copy for another PC, without this PC's saved characters, logs or settings: release\MOD-AC2S-<version>-build<count>.zip
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Make-Package.ps1
rem The players' download: release\MOD-AC2S-Player-<version>-build<count>.zip
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Make-PlayerPackage.ps1
echo Built MOD-AC2S build %BUILD%: dist\MOD-AC2S.exe and dist\player\MOD-AC2S Player.exe
exit /b 0

:failed
echo Build failed. Build count stays at %LAST%.
exit /b 1

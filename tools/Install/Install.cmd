@echo off
rem Installs this program for the signed-in Windows user: no administrator rights, Start menu and desktop shortcuts, and an entry in
rem Settings ^> Apps ^> Installed apps to remove it. Run it from the folder the ZIP was extracted to.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Setup.ps1" %*
if errorlevel 1 pause

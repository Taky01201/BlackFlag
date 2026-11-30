@echo off
rem Get the newest BlackFlag from GitHub and rebuild. Close BlackFlag first.
cd /d "%~dp0"
tasklist /FI "IMAGENAME eq BlackFlag.exe" | find /i "BlackFlag.exe" >nul && (echo Close BlackFlag first, then run this again. & pause & exit /b 1)
git pull --ff-only || (echo git pull failed: see above. & pause & exit /b 1)
cd src\BlackFlag
dotnet build -c Release -v q || (pause & exit /b 1)
echo Updated. Start BlackFlag from the desktop.
pause

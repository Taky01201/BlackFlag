@echo off
rem BlackFlag setup for a new PC: downloads Ghidra 12.2 + Java 25 into tools\ (about 1.2 GB, once),
rem builds BlackFlag and puts a shortcut on the desktop. Run it again any time: it skips what's already there.
rem Needs: git, the .NET 10 SDK (winget install Microsoft.DotNet.SDK.10). Windows' own curl + tar do the downloads.
setlocal
cd /d "%~dp0"
set "ROOT=%CD%"
if not exist tools mkdir tools

where dotnet >nul 2>nul || (echo .NET SDK missing: run  winget install Microsoft.DotNet.SDK.10  then this again. & pause & exit /b 1)

dir /b /ad tools\jdk-* >nul 2>nul
if errorlevel 1 (
  echo [1/3] Downloading Java 25 ...
  curl -L --fail -o tools\jdk.zip "https://api.adoptium.net/v3/binary/latest/25/ga/windows/x64/jdk/hotspot/normal/eclipse" || goto :fail
  tar -xf tools\jdk.zip -C tools || goto :fail
  del tools\jdk.zip
) else echo [1/3] Java already there.
for /f "delims=" %%d in ('dir /b /ad /o-n tools\jdk-*') do if not defined JDK set "JDK=%ROOT%\tools\%%d"

if not exist tools\ghidra_12.2_PUBLIC (
  echo [2/3] Downloading Ghidra 12.2 ^(about 500 MB^) ...
  curl -L --fail -o tools\ghidra.zip "https://github.com/NationalSecurityAgency/ghidra/releases/download/Ghidra_12.2_build/ghidra_12.2_PUBLIC_20261016.zip" || goto :fail
  tar -xf tools\ghidra.zip -C tools || goto :fail
  del tools\ghidra.zip
) else echo [2/3] Ghidra already there.
rem Ghidra uses our Java (this PC's path)
powershell -NoProfile -Command "$f='tools\ghidra_12.2_PUBLIC\support\launch.properties'; $t=(Get-Content $f) | Where-Object { $_ -notmatch '^JAVA_HOME_OVERRIDE=' }; Set-Content $f (@($t) + 'JAVA_HOME_OVERRIDE=%JDK%')"

echo [3/3] Building BlackFlag ...
cd /d "%ROOT%\src\BlackFlag"
dotnet build -c Release -v q || goto :fail
set "EXE=%ROOT%\src\BlackFlag\bin\Release\net10.0-windows\BlackFlag.exe"
powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\BlackFlag.lnk'); $s.TargetPath='%EXE%'; $s.WorkingDirectory='%ROOT%\src\BlackFlag\bin\Release\net10.0-windows'; $s.Save()"
echo.
echo Done. BlackFlag is on your desktop. First start: choose a passphrase (each PC has its own).
pause
exit /b 0

:fail
echo.
echo Something failed (see above). Check the internet connection and run setup.cmd again.
pause
exit /b 1

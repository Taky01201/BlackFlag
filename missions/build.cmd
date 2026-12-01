@echo off
rem Builds the mission targets (missions\src\*.c -> missions\bin\*.exe). Needs Visual Studio Build Tools (C++).
rem Only Claude / the BlackFlag author runs this: the finished .exe files are in git and embedded in BlackFlag.
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0src"
for %%f in (m*.c) do (
  cl /nologo /O1 /GS- /Gs9999999 /W3 %%f /Fo..\bin\ /Fe..\bin\%%~nf.exe /link /NODEFAULTLIB /ENTRY:start /SUBSYSTEM:CONSOLE kernel32.lib ws2_32.lib advapi32.lib /MANIFEST:NO /DEBUG:NONE >..\bin\build.log || (type ..\bin\build.log & exit /b 1)
)
del ..\bin\*.obj ..\bin\build.log 2>nul
dir /b ..\bin

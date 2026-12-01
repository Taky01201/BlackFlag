@echo off
rem build_arch.cmd <64|32> <files> <suffix|none>: used by build.cmd
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars%1.bat" >nul 2>nul
set SUF=%3
if "%3"=="none" set SUF=
cd /d "%~dp0src"
for %%f in (%2) do (
  cl /nologo /O1 /GS- /Gs9999999 /W3 %%f /Fo..\bin\ /Fe..\bin\%%~nf%SUF%.exe /link /NODEFAULTLIB /ENTRY:start /SUBSYSTEM:CONSOLE kernel32.lib ws2_32.lib advapi32.lib wininet.lib /MANIFEST:NO /DEBUG:NONE >..\bin\build.log || (type ..\bin\build.log & exit /b 1)
)

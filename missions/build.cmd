@echo off
rem Builds the mission targets (missions\src\*.c -> missions\bin\*.exe). Needs Visual Studio Build Tools (C++).
rem Only Claude / the BlackFlag author runs this: the finished .exe files are in git and embedded in BlackFlag.
rem Every mission is built 64-bit; the ANATOMY ones (m12*) also 32-bit (*_x86.exe), so the quiz can differ.
cmd /c "%~dp0build_arch.cmd" 64 m*.c none || exit /b 1
cmd /c "%~dp0build_arch.cmd" 32 m12*.c _x86 || exit /b 1
del "%~dp0bin\*.obj" "%~dp0bin\build.log" 2>nul
dir /b "%~dp0bin"

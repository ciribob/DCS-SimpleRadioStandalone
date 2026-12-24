@echo off
REM Builds win-x64\srs_miniaudio.dll. Requires Visual Studio with the C++ x64 toolset.
setlocal
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (echo ERROR: vswhere not found & exit /b 1)
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"
if not defined VSDIR (echo ERROR: VC++ toolset not installed & exit /b 1)
call "%VSDIR%\VC\Auxiliary\Build\vcvars64.bat" >nul || (echo ERROR: vcvars64 failed & exit /b 1)

cd /d "%~dp0"
if not exist build mkdir build
if not exist win-x64 mkdir win-x64
cl /nologo /O2 /W3 /wd4505 /MT /LD /Brepro /Fobuild\ srs_miniaudio.c /Fe:win-x64\srs_miniaudio.dll ^
   /link /IMPLIB:build\srs_miniaudio.lib /Brepro || (echo ERROR: build failed & exit /b 1)
endlocal

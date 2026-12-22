@echo off
REM Build the webrtc_plugin.dll logging shim (x64).
REM Requires Visual Studio with the C++ x64 toolset (cl + ml64).
setlocal

REM --- locate and enter the MSVC x64 dev environment ---
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (echo ERROR: vswhere not found & exit /b 1)
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"
if not defined VSDIR (echo ERROR: VC++ toolset not installed & exit /b 1)
call "%VSDIR%\VC\Auxiliary\Build\vcvars64.bat" >nul || (echo ERROR: vcvars64 failed & exit /b 1)

cd /d "%~dp0"

REM --- the generated thunks/def/export table are committed; regenerate them only when asked:
REM     build.bat -Dll "<path to the real webrtc_plugin.dll>"   (after a DCS update changes its exports)
if not "%~1"=="" (
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\gen.ps1 %* || (echo ERROR: gen.ps1 failed & exit /b 1)
)

if not exist build mkdir build
cd build

ml64 /nologo /c /Fo thunks.obj ..\src\thunks.asm            || (echo ERROR: ml64 failed & exit /b 1)
cl /nologo /c /O2 /W3 /MT ..\src\dllmain.c ..\src\generated_exports.c || (echo ERROR: cl failed & exit /b 1)
link /nologo /DLL /MACHINE:X64 /OUT:webrtc_plugin.dll ^
     /DEF:..\src\exports.def ^
     thunks.obj dllmain.obj generated_exports.obj ^
     kernel32.lib || (echo ERROR: link failed & exit /b 1)

echo.
echo === Built build\webrtc_plugin.dll ===
dumpbin /exports webrtc_plugin.dll | "%SystemRoot%\System32\find.exe" /c "    " 2>nul
echo (compare the export count above against the original's 88)
endlocal

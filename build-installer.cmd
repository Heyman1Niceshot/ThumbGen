@echo off
rem Builds ThumbGen (Release) and the Windows installer release\ThumbGen-<version>-Setup.exe
rem Needs: .NET Framework 4.8 (MSBuild ships with it) and Inno Setup 6
rem        (winget install JRSoftware.InnoSetup)
setlocal
cd /d "%~dp0"

set "VERSION=1.5.0"

rem ---- MSBuild ----
set "MSBUILD="
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2^>nul`) do set "MSBUILD=%%i"
if not defined MSBUILD set "MSBUILD=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
if not exist "%MSBUILD%" (
  echo MSBuild not found. Install .NET Framework 4.8 or Visual Studio Build Tools.
  exit /b 1
)

rem ---- Inno Setup compiler ----
set "ISCC="
for %%p in ("%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" "%ProgramFiles%\Inno Setup 6\ISCC.exe") do if not defined ISCC if exist %%p set "ISCC=%%~p"
if not defined ISCC (
  echo Inno Setup 6 not found. Install it with:  winget install JRSoftware.InnoSetup
  exit /b 1
)

echo === Building Release ===
"%MSBUILD%" ThumbGen.sln /t:Build /p:Configuration=Release /p:SignManifests=false /m /nologo /v:minimal
if errorlevel 1 exit /b 1

echo === Staging default template ===
if exist "Output\InstallerStaging" rmdir /s /q "Output\InstallerStaging"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath 'ThumbGen\Presets\_Default ThumbGen Template_.zip' -DestinationPath 'Output\InstallerStaging\Templates' -Force"
if errorlevel 1 exit /b 1

echo === Building installer ===
"%ISCC%" /Qp /DMyAppVersion=%VERSION% "installer\ThumbGen.iss"
if errorlevel 1 exit /b 1

echo.
echo Done: release\ThumbGen-%VERSION%-Setup.exe
endlocal

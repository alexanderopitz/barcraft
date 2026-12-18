@echo off
rem Prepares the files for a GitHub release in the folder "release":
rem   Barcraft.exe         the program
rem   Barcraft.exe.sha256  its checksum (the updater checks the download against it)
rem Run build.bat first. Then attach both files to a new release on GitHub.
setlocal
cd /d "%~dp0"
title Barcraft - Release

if not exist Barcraft.exe (
  echo Barcraft.exe was not found. Run build.bat first.
  pause
  exit /b 1
)

if not exist release mkdir release
copy /y Barcraft.exe release\Barcraft.exe >nul
powershell -NoProfile -Command "$h = (Get-FileHash 'release\Barcraft.exe' -Algorithm SHA256).Hash.ToLower(); [IO.File]::WriteAllText('release\Barcraft.exe.sha256', $h + '  Barcraft.exe')"
if errorlevel 1 (
  echo The checksum could not be created.
  pause
  exit /b 1
)

for /f "tokens=2 delims==" %%v in ('findstr /c:"public const string Version" Updater.cs') do set "VER=%%v"
set "VER=%VER: =%"
set "VER=%VER:"=%"
set "VER=%VER:;=%"

echo.
echo Release files are ready in the folder "release":
echo   Barcraft.exe
echo   Barcraft.exe.sha256
echo.
echo On GitHub: Releases - "Draft a new release"
echo   Tag:   v%VER%
echo   Attach both files and click "Publish release".
echo Press any key to close this window.
pause >nul

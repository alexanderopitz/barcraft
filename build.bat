@echo off
rem Builds Barcraft.exe with the C# compiler that ships with Windows (.NET Framework 4).
rem Nothing needs to be installed.
setlocal
cd /d "%~dp0"
title Barcraft - Build

tasklist /fi "imagename eq Barcraft.exe" 2>nul | find /i "Barcraft.exe" >nul
if not errorlevel 1 goto running

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" goto nocompiler
set "CSC=%FW%\csc.exe"

set "BASE=/nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /out:Barcraft.exe"
set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Design.dll /r:System.Web.Extensions.dll"

rem ---- Attempt 1: with Windows media control (cover, title from Spotify/YouTube Music) ----
set "WM=%WINDIR%\System32\WinMetadata"
if not exist "%WM%\Windows.Media.winmd" goto plain

> smtc.rsp echo /define:SMTC
for %%f in ("%WM%\*.winmd") do >> smtc.rsp echo /r:"%%~f"
for %%d in (System.Runtime System.Runtime.WindowsRuntime System.Runtime.InteropServices.WindowsRuntime System.Threading.Tasks System.ObjectModel) do call :addref %%d

echo Building Barcraft with media control ...
"%CSC%" %BASE% %REFS% @smtc.rsp *.cs > build_media_log.txt 2>&1
if not errorlevel 1 (
  del smtc.rsp >nul 2>&1
  del build_media_log.txt >nul 2>&1
  echo.
  echo Done: Barcraft.exe was created ^(with media control^).
  goto done
)
echo Media control could not be included - building without it (details: build_media_log.txt).
del smtc.rsp >nul 2>&1

:plain
"%CSC%" %BASE% %REFS% *.cs
if errorlevel 1 goto failed
echo.
echo Done: Barcraft.exe was created.
echo Note: media runs in simple mode (title from the Spotify / YouTube Music window, media keys).
goto done

:addref
if exist "%FW%\%1.dll" (
  >> smtc.rsp echo /r:"%FW%\%1.dll"
  goto :eof
)
for /f "delims=" %%p in ('dir /s /b "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\%1\%1.dll" 2^>nul') do (
  >> smtc.rsp echo /r:"%%p"
  goto :eof
)
goto :eof

:running
echo Barcraft is currently running.
echo Please exit it first: right-click the bar - "Exit Barcraft".
echo Press any key to close this window.
pause >nul
exit /b 1

:nocompiler
echo The .NET Framework 4 compiler was not found.
echo It is normally present on Windows 10/11.
echo Press any key to close this window.
pause >nul
exit /b 1

:failed
echo.
echo An error occurred while compiling - see above.
echo Press any key to close this window.
pause >nul
exit /b 1

:done
echo Double-click Barcraft.exe to start the bar.
echo Press any key to close this window.
pause >nul

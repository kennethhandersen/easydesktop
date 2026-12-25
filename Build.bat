@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

rem Build to a new file first, so the old version stays if something goes wrong
"%CSC%" /nologo /target:winexe /optimize /codepage:65001 /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /win32icon:easydesktop.ico /out:EasyDesktop.new.exe EasyDesktop.cs
if errorlevel 1 (
  echo.
  echo Something went wrong - see the error above.
  pause
  exit /b 1
)

rem Close the program if it is running, so the file can be replaced
taskkill /f /im EasyDesktop.exe >nul 2>&1 && timeout /t 2 /nobreak >nul
move /y EasyDesktop.new.exe EasyDesktop.exe >nul
if errorlevel 1 (
  echo EasyDesktop.exe could not be replaced.
  pause
  exit /b 1
)

rem Put a shortcut on the desktop; the program stays in this folder
powershell -NoProfile -Command "$d = (Get-Location).Path; $s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'EasyDesktop.lnk')); $s.TargetPath = Join-Path $d 'EasyDesktop.exe'; $s.WorkingDirectory = $d; $s.Save()"
if errorlevel 1 echo The desktop shortcut could not be made.

start "" EasyDesktop.exe

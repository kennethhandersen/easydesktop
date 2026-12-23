@echo off
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

rem Byg foerst til en ny fil, saa den gamle version bliver, hvis noget gaar galt
"%CSC%" /nologo /target:winexe /optimize /codepage:65001 /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /win32icon:easydesktop.ico /out:EasyDesktop.ny.exe EasyDesktop.cs
if errorlevel 1 (
  echo.
  echo Noget gik galt - se fejlen ovenfor. / Something went wrong - see the error above.
  pause
  exit /b 1
)

rem Luk programmet, hvis det koerer, saa filen kan erstattes
taskkill /f /im EasyDesktop.exe >nul 2>&1 && timeout /t 2 /nobreak >nul
move /y EasyDesktop.ny.exe EasyDesktop.exe >nul
if errorlevel 1 (
  echo EasyDesktop.exe kunne ikke erstattes. / EasyDesktop.exe could not be replaced.
  pause
  exit /b 1
)

rem Lav en genvej paa skrivebordet; programmet bliver i denne mappe
powershell -NoProfile -Command "$d = (Get-Location).Path; $g = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'EasyDesktop.lnk')); $g.TargetPath = Join-Path $d 'EasyDesktop.exe'; $g.WorkingDirectory = $d; $g.Save()"
if errorlevel 1 echo Genvejen kunne ikke laves. / The desktop shortcut could not be made.

start "" EasyDesktop.exe

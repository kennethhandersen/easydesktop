@echo off
cd /d "%~dp0"
echo Getting the newest version...
rem Everything is on one line, because this file itself is replaced along the way
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $t=Join-Path $env:TEMP ('easydesktop-'+[guid]::NewGuid()); try { New-Item -ItemType Directory $t | Out-Null; Invoke-WebRequest -UseBasicParsing 'https://github.com/kennethhandersen/easydesktop/archive/refs/heads/main.zip' -OutFile (Join-Path $t 'new.zip'); Expand-Archive (Join-Path $t 'new.zip') $t; $k=Join-Path $t 'easydesktop-main'; if (-not (Test-Path (Join-Path $k 'EasyDesktop.cs'))) { throw 'The files are missing in the repo' }; Copy-Item (Join-Path $k '*') (Get-Location).Path -Recurse -Force } catch { Write-Host ('Error: '+$_.Exception.Message); exit 1 } finally { Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue }" && (call Build.bat & exit /b) || (echo The update could not be downloaded. & pause & exit /b 1)

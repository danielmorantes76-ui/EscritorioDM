@echo off
taskkill /im EscritorioDM.exe /f >nul 2>&1
timeout /t 1 >nul
start "" "%~dp0EscritorioDM.exe" --restaurar

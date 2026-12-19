@echo off
cd /d "%~dp0"
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
taskkill /im EscritorioDM.exe /f >nul 2>&1
timeout /t 2 >nul
if exist EscritorioDM.exe start "" /wait EscritorioDM.exe --restaurar
"%NET%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /win32manifest:src\app.manifest /win32icon:src\dm.ico /lib:"%NET%","%NET%\WPF" /r:System.dll,System.Core.dll,System.Data.dll,System.Drawing.dll,System.Xml.dll,System.Runtime.Serialization.dll,System.Xaml.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,UIAutomationTypes.dll,System.Management.dll /resource:src\festivos.gz,festivos.gz /out:EscritorioDM.exe src\*.cs
if errorlevel 1 (echo. & echo Hubo errores al compilar. & pause) else (start "" EscritorioDM.exe)

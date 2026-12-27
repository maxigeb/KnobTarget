@echo off
rem Builds dist\KnobTarget.exe with the C# compiler that is included in Windows.
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist dist mkdir dist
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:src\KnobTarget.ico /out:dist\KnobTarget.exe src\KnobTarget.cs
if errorlevel 1 exit /b 1
echo Built dist\KnobTarget.exe

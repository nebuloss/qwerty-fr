@echo off
rem Usage: test.bat [layout.klc] [reference.dll]. Tests what build.bat made.
setlocal
set ROOT=%~dp0..
set OUT=%ROOT%\build
set KLC=%~1
if "%KLC%"=="" set KLC=%ROOT%\layout\qwerty-fr.klc
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe

rem Windows loads the 32-bit DLL in 32-bit processes only.
for %%P in (x64 x86) do (
  "%CSC%" /nologo /warn:4 /warnaserror+ /platform:%%P /main:QwertyFr.Installer.Tests.InstallerTests /out:"%OUT%\tests-%%P.exe" "%ROOT%\src\*.cs" "%ROOT%\tests\*.cs" || exit /b 1
  "%OUT%\tests-%%P.exe" "%KLC%" "%OUT%" %2 || exit /b 1
)

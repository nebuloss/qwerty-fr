@echo off
rem Usage: build.bat [version] [layout.klc], for example build.bat 1.2.3
setlocal
set ROOT=%~dp0..
set OUT=%ROOT%\build
set VERSION=%~1
if "%VERSION%"=="" set VERSION=0.0.0
set KLC=%~2
if "%KLC%"=="" set KLC=%ROOT%\layout\qwerty-fr.klc
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FLAGS=/nologo /optimize+ /warn:4 /warnaserror+

if exist "%OUT%" rmdir /s /q "%OUT%"
mkdir "%OUT%" || exit /b 1
"%CSC%" %FLAGS% /target:winexe /out:"%OUT%\LanguageList.exe" "%ROOT%\actions\LanguageList.cs" || exit /b 1
"%CSC%" %FLAGS% /target:exe /out:"%OUT%\builder.exe" "%ROOT%\src\*.cs" || exit /b 1
"%OUT%\builder.exe" "%KLC%" %VERSION% "%OUT%\LanguageList.exe" "%OUT%" || exit /b 1

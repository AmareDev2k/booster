@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Install Microsoft .NET Framework 4.8 and try again.
    goto :failed
)
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /warnaserror+ /utf8output /codepage:65001 /win32icon:assets\amare.ico /win32manifest:src\app.manifest /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /out:dist\Amare-Booster.exe src\*.cs
if errorlevel 1 goto :failed
echo Built "%CD%\dist\Amare-Booster.exe"
popd
exit /b 0
:failed
echo Build failed. If Amare-Booster is open, close it before building again.
if /i not "%~1"=="--batch" pause
popd
exit /b 1

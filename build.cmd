@echo off
setlocal enableextensions
pushd "%~dp0" || exit /b 1

set "CONFIG=Release"
set "DEBUG_REQ=0"
set "PROTECT=false"
set "BATCH=0"

:parse_args
if "%~1"=="" goto :args_done
if /i "%~1"=="--debug" (
    set "CONFIG=Debug"
    set "DEBUG_REQ=1"
    shift
    goto :parse_args
)
if /i "%~1"=="--protected" (
    set "CONFIG=Release"
    set "PROTECT=true"
    shift
    goto :parse_args
)
if /i "%~1"=="--batch" (
    set "BATCH=1"
    shift
    goto :parse_args
)
echo Unknown option: %~1
echo Usage: build.cmd [--debug] [--protected] [--batch]
popd
exit /b 1

:args_done
if "%DEBUG_REQ%"=="1" if /i "%PROTECT%"=="true" (
    echo --debug and --protected cannot be combined. Protected builds target Release only.
    echo Usage: build.cmd [--debug] [--protected] [--batch]
    popd
    exit /b 1
)
set "MSBUILD="
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist "%VSWHERE%" (
    for /f "usebackq delims=" %%I in (`"%VSWHERE%" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2^>nul`) do (
        if not defined MSBUILD if exist "%%I" set "MSBUILD=%%I"
    )
)
if not defined MSBUILD set "MSBUILD=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if not exist "%MSBUILD%" set "MSBUILD=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
if not exist "%MSBUILD%" (
    echo MSBuild for .NET Framework 4.8 was not found. Install Microsoft .NET Framework 4.8 or Visual Studio 2022 and try again.
    goto :failed
)

"%MSBUILD%" "Amare-Booster.sln" /nologo /m:1 /t:Build /v:minimal /p:Configuration=%CONFIG%;Platform="Any CPU";ProtectRelease=%PROTECT%
if errorlevel 1 goto :failed

if /i "%CONFIG%"=="Debug" (
    if not exist "%CD%\bin\Debug\Amare-Booster.exe" goto :failed
    echo Built Debug EXE: "%CD%\bin\Debug\Amare-Booster.exe"
) else if /i "%PROTECT%"=="true" (
    if not exist "%CD%\dist\protected\Amare-Booster.exe" (
        echo Protected Release EXE was not produced. Ordinary Release EXE remains usable at "%CD%\dist\Amare-Booster.exe"
        goto :failed
    )
    echo Built Protected Release EXE: "%CD%\dist\protected\Amare-Booster.exe"
) else (
    if not exist "%CD%\dist\Amare-Booster.exe" goto :failed
    echo Built Release EXE: "%CD%\dist\Amare-Booster.exe"
)
popd
exit /b 0

:failed
echo Build failed. If Amare-Booster is open, close it before building again.
if "%BATCH%"=="0" pause
popd
exit /b 1

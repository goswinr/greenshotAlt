@echo off
rem Exits the running Greenshot, builds this repo and starts the new build.
rem   rebuild.cmd          the Release build, the one Windows starts at logon
rem   rebuild.cmd Debug    the Debug build
setlocal EnableExtensions EnableDelayedExpansion

set "CONFIG=%~1"
if not defined CONFIG set "CONFIG=Release"
if /i not "%CONFIG%"=="Release" if /i not "%CONFIG%"=="Debug" (
    echo Usage: %~nx0 [Release^|Debug]
    exit /b 2
)

rem Windows find, not the one of Git Bash (or another Unix shell) earlier in PATH
set "FIND=%SystemRoot%\System32\find.exe"
set "ROOT=%~dp0"
set "OUT=%ROOT%src\Greenshot\bin\%CONFIG%\net480"
set "EXE=%OUT%\Greenshot.exe"

rem 1. Exit Greenshot: politely first (it can still ask about unsaved images), killed after 20 seconds
call :isRunning || goto :build
echo Asking Greenshot to exit...
if exist "%EXE%" "%EXE%" --exit
for /l %%i in (1,1,20) do (
    call :isRunning || goto :build
    ping -n 2 127.0.0.1 >nul
)
echo Greenshot didn't exit within 20 seconds, killing it.
taskkill /f /im Greenshot.exe >nul
ping -n 2 127.0.0.1 >nul

:build
rem 2. Build Greenshot and the plugins, not the installer, the light edition or the C++ projects.
rem    One node (-m:1): Greenshot.Base is also built through project references, in parallel those builds collide in obj.
set "TARGETS=Greenshot"
for /d %%P in ("%ROOT%src\Greenshot.Plugin.*") do (
    rem Removed plugins can leave bin/obj folders behind after a merge.
    if exist "%%P\%%~nxP.csproj" (
        set "NAME=%%~nxP"
        set "TARGETS=!TARGETS!;!NAME:.=_!"
    )
)
echo Building %CONFIG%...
rem Keep WPF and source-generator intermediates separate from the IDE's background builds.
rem Sharing obj\Release lets a design-time markup compile delete files this build is still using.
dotnet build "%ROOT%src\Greenshot.sln" -c %CONFIG% -m:1 -nr:false "-t:%TARGETS%" "-p:IntermediateOutputPath=obj\rebuild\%CONFIG%/" "-p:CompilerGeneratedFilesOutputPath=obj\rebuild\%CONFIG%\generated"
if errorlevel 1 (
    echo Build failed, Greenshot is not started.
    goto :fail
)

rem 3. Start the new build. Not with start: Greenshot would inherit this window's output handles, and whoever reads the
rem    output of this script (a pipe, a task runner) would wait until Greenshot exits.
echo Starting %EXE%
powershell -NoProfile -Command "Start-Process -FilePath '%EXE%' -WorkingDirectory '%OUT%'"
exit /b %errorlevel%

:isRunning
tasklist /fi "imagename eq Greenshot.exe" /nh 2>nul | "%FIND%" /i "Greenshot.exe" >nul
exit /b %errorlevel%

:fail
rem Keep the window open when started with a double click
echo %CMDCMDLINE% | "%FIND%" /i "%~f0" >nul && pause
exit /b 1

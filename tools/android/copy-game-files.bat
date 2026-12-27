@echo off
rem Copies the game files of your own MapleStory 2 client onto a phone with MS2Godot, over a USB cable (Linux and Mac:
rem copy-game-files.sh). It needs adb and USB debugging turned on on the phone. docs/android.md has the steps.
rem
rem   copy-game-files.bat <client folder> [--no-films]      or drop the client's folder Data onto this file
rem
rem Files that are on the phone already, by name and size, are left alone, so after a break start it again. Nothing on this PC
rem is changed. A folder with & in its path cannot be dropped: give it in quotes in a command prompt.
rem With more than one phone set ANDROID_SERIAL (adb devices).
rem For the files of one server beside the first ones: set MS2_TO=Data2 before you start it.
setlocal EnableExtensions DisableDelayedExpansion
set "APP=org.ms2godot.client"
if defined MS2_APP set "APP=%MS2_APP%"
set "TO=Data"
if defined MS2_TO set "TO=%MS2_TO%"
rem Both become a part of commands on the phone: anything but the letters and digits is refused.
for /f "eol=~ delims=abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789" %%S in ("%TO%") do if not "%%S"=="" (set "WHY=MS2_TO is a folder's name of letters and digits, for example Data2." & goto :failed)
for /f "eol=~ delims=abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._" %%S in ("%APP%") do if not "%%S"=="" (set "WHY=MS2_APP is an app's package name." & goto :failed)
set "FROM=%~1"
set "FILMS=1"
if /i "%~2"=="--no-films" set "FILMS="
if /i "%~1"=="--no-films" (set "FILMS=" & set "FROM=%~2")
if not defined FROM set /p "FROM=The client's folder Data: "
if not defined FROM (set "WHY=Say where the client is: drop its folder Data onto this file, or give the folder behind the name." & goto :failed)
set "FROM=%FROM:"=%"

set "DATA="
if exist "%FROM%\Data\Data\Xml.m2d" set "DATA=%FROM%\Data\Data"
if exist "%FROM%\Data\Xml.m2d" set "DATA=%FROM%\Data"
if exist "%FROM%\Xml.m2d" set "DATA=%FROM%"
if not defined DATA (set "WHY=No game files there: the folder Data of a MapleStory 2 client has Xml.m2d in it." & goto :failed)

if exist "%~dp0adb.exe" set "PATH=%~dp0;%PATH%"
if exist "%~dp0platform-tools\adb.exe" set "PATH=%~dp0platform-tools;%PATH%"
if defined LOCALAPPDATA set "PATH=%PATH%;%LOCALAPPDATA%\Android\Sdk\platform-tools"
adb version >nul 2>&1
if errorlevel 1 (set "WHY=adb is missing. It is in Google's SDK Platform-Tools (developer.android.com/tools/releases/platform-tools): unpack them beside this file." & goto :failed)

set "STATE="
for /f "delims=" %%S in ('adb get-state 2^>nul') do set "STATE=%%S"
if not "%STATE%"=="device" (
    adb get-state
    set "WHY=No phone to copy to. Connect it, turn on USB debugging in its developer options and allow this PC on its screen. With more than one phone set ANDROID_SERIAL (adb devices)."
    goto :failed
)
set "THERE="
for /f "delims=" %%S in ('adb shell pm path %APP% 2^>nul') do set "THERE=%%S"
if not defined THERE (set "WHY=MS2Godot is not on this phone. Install it first." & goto :failed)

rem The app makes its folder at its first start: one made from here it could not read.
set "FILES=/sdcard/Android/data/%APP%/files"
adb shell monkey -p %APP% -c android.intent.category.LAUNCHER 1 >nul 2>&1
set /a TRIES=0
:wait
set "THERE="
for /f "delims=" %%S in ('adb shell "ls -d %FILES% 2>/dev/null"') do set "THERE=%%S"
if defined THERE goto :ready
set /a TRIES+=1
if %TRIES% geq 60 (set "WHY=MS2Godot did not make its folder. Start it once on the phone, then start this again." & goto :failed)
ping -n 2 127.0.0.1 >nul
goto :wait
:ready

set /a COPIED=0, COUNT=0, NEED=0, FREE=0
set "DO=count"
call :all || goto :failed
for /f "skip=1 tokens=4" %%S in ('adb shell "df -k %FILES%"') do set "FREE=%%S"
set /a FREE=FREE/977, WANTED=NEED+200
echo %COUNT% files to copy, %NEED% MB; %FREE% MB are free on the phone. Its first start needs 1700 MB more.
if %COUNT% gtr 0 if %FREE% leq %WANTED% (set "WHY=Not enough room on the phone. Without the films (--no-films) it takes less." & goto :failed)
set "DO=copy"
call :all || goto :failed
adb shell chmod -R a+rX %FILES%/%TO% >nul 2>&1
echo Done, %COPIED% files copied. On the phone press Start the game.
echo.
pause
endlocal
exit /b 0

:all
rem Each list after its data and the first file the game looks for last: a copy that was broken off never looks whole.
for %%N in (Exported Gfx Image asset-web-metadata Model/Camera Model/Character Model/Effect Model/Item Model/Map Model/Npc Model/Path Model/Textures Model/Tool) do (
    call :file "Resource/%%N.m2d" || exit /b 1
    call :file "Resource/%%N.m2h" || exit /b 1
)
if defined FILMS for %%N in (Common Emotion Item) do if exist "%DATA%\Resource\Movie\%%N.m2d" (
    call :file "Resource/Movie/%%N.m2d" || exit /b 1
    call :file "Resource/Movie/%%N.m2h" || exit /b 1
)
for %%F in ("%DATA%\Sound\MS2Sound*.fsb" "%DATA%\Sound\MS2Sound*.fev") do call :file "Sound/%%~nxF" || exit /b 1
call :file "Xml.m2d" || exit /b 1
call :file "Xml.m2h" || exit /b 1
exit /b 0

:file
rem %1: a file under Data, with forward slashes
set "NAME=%~1"
set "LOCAL=%DATA%\%NAME:/=\%"
set "SIZE="
for %%S in ("%LOCAL%") do set "SIZE=%%~zS"
if not defined SIZE (set "WHY=Not in the client's folder: %NAME%" & exit /b 1)
call :there
if "%HAVE%"=="%SIZE%" exit /b 0
rem millions: a size is more than the command prompt can count
if "%DO%"=="count" (set /a COUNT+=1, NEED+=%SIZE:~0,-6%+1 & exit /b 0)
echo %NAME%
rem adb makes the folders on the way
adb push "%LOCAL%" "%FILES%/%TO%/%NAME%"
if errorlevel 1 (set "WHY=The copy ended early: no room on the phone, or the cable. Start this again: it goes on with this file." & exit /b 1)
call :there
if not "%HAVE%"=="%SIZE%" (set "WHY=%NAME% did not come over whole. Start this again." & exit /b 1)
set /a COPIED+=1
exit /b 0

:there
set "HAVE="
for /f "delims=" %%S in ('adb shell "stat -c %%s '%FILES%/%TO%/%NAME%' 2>/dev/null"') do set "HAVE=%%S"
exit /b 0

:failed
echo %WHY%
echo.
pause
endlocal
exit /b 1

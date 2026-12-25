@echo off
rem Makes "ACR Recce.zip": unpack it anywhere and open the app, or drop it on ACR Launcher's window.
rem "package.bat public" leaves out game\stages, which is made from the game's own files.
cd /d "%~dp0"
call "%~dp0build.bat" || exit /b 1
if not exist "ACR Recce.exe" exit /b 1
set P=build\pack\ACR Recce
set Z=ACR Recce.zip
if "%~1"=="public" set Z=ACR_Recce.zip
if exist build\pack rmdir /s /q build\pack
mkdir "%P%\Scripts" "%P%\game\loader"
copy /y "ACR Recce.exe" "%P%" >nul || exit /b 1
copy /y "Pacenote guide.pdf" "%P%" >nul
copy /y README.md "%P%" >nul
copy /y LICENSE "%P%" >nul
copy /y "game\ACR Recce\Scripts\main.lua" "%P%\Scripts" >nul || exit /b 1
copy /y game\stages.txt "%P%\game" >nul || exit /b 1
copy /y game\names.txt "%P%\game" >nul || exit /b 1
copy /y game\loader\* "%P%\game\loader" >nul || exit /b 1
type nul > "%P%\enabled.txt"
if not "%~1"=="public" xcopy /q /i game\stages "%P%\game\stages" >nul
if exist "%Z%" del "%Z%"
"%SystemRoot%\System32\tar.exe" -a -c -f "%Z%" -C build\pack "ACR Recce" || exit /b 1
rmdir /s /q build\pack
echo Made %Z%

@echo off
rem Builds and runs the checks. test.bat [part] ["stock notes.yml"]   part: all, straight, mirror, other, words, ahead, speech, memory, build
cd /d "%~dp0"
if not exist build mkdir build
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize /platform:x64 /out:build\tests.exe /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.Core.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\System.Speech.dll" src\Core.cs src\Scene.cs src\Engine.cs src\Edit.cs src\Share.cs src\Link.cs src\Sim.cs src\Devices.cs src\Voice.cs src\Tests.cs || exit /b 1
if "%~1"=="build" exit /b 0
build\tests.exe %*

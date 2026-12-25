@echo off
rem Builds "ACR Recce.exe" with the compiler that comes with Windows. Nothing to install.
cd /d "%~dp0"
set F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%F%\csc.exe" /nologo /optimize /target:winexe /platform:x64 /out:"ACR Recce.exe" /win32icon:src\icon.ico /resource:src\icon.ico,icon.ico /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll /r:"%F%\WPF\System.Speech.dll" src\Core.cs src\Scene.cs src\Engine.cs src\Edit.cs src\Share.cs src\Link.cs src\Sim.cs src\Devices.cs src\Voice.cs src\Paper.cs src\Review.cs src\Ride.cs src\App.cs

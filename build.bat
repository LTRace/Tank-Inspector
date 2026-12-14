@echo off
REM Builds Tank Inspector (Release) with Visual Studio 2019/2022 or Build Tools.
REM Needs: "Desktop development with .NET" workload + .NET Framework 4.8 targeting pack.
setlocal
set VSWHERE="%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist %VSWHERE% (echo Visual Studio / Build Tools not found. & pause & exit /b 1)
for /f "usebackq tokens=*" %%i in (`%VSWHERE% -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSBUILD="%%i"
if not defined MSBUILD (echo MSBuild not found. & pause & exit /b 1)
cd /d "%~dp0"
echo Restoring NuGet packages...
%MSBUILD% TankInspector.sln -t:restore -p:RestorePackagesConfig=true -v:minimal || goto :fail
echo Building...
%MSBUILD% TankInspector.sln -p:Configuration=Release -p:Platform="Any CPU" -v:minimal || goto :fail
echo.
echo Done. Output: %~dp0bin\Release\Smellyriver.TankInspector.exe
pause
exit /b 0
:fail
echo BUILD FAILED
pause
exit /b 1

@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
    echo Install the .NET 8 SDK first.
    pause
    exit /b 1
)
dotnet run --project "tests\VCVH.Tests" --configuration Release
if errorlevel 1 goto :fail
dotnet publish "src\VCVH.Creator" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o "artifacts\creator-win-x64"
if errorlevel 1 goto :fail
echo Output: artifacts\creator-win-x64\VCVH.Creator.exe
pause
exit /b 0
:fail
echo Build failed. Do not distribute the output.
pause
exit /b 1

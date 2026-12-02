@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
    echo .NET 8 SDK is required for the source launcher.
    echo https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)
dotnet run --project "src\VCVH.Creator" --configuration Release
if errorlevel 1 (
    echo VCVH Creator failed to start.
    pause
    exit /b 1
)
exit /b 0

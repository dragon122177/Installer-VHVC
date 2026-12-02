@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -Command "$root=Get-Location; $p=Join-Path $root 'artifacts\creator-updates\active.txt'; if(Test-Path -LiteralPath $p){$id=(Get-Content -LiteralPath $p -Raw).Trim(); if($id -cmatch '^[0-9a-f]{12}-[0-9a-f]{8}$'){$exe=Join-Path $root ('artifacts\creator-updates\'+$id+'\VCVH.Creator.exe'); if(Test-Path -LiteralPath $exe){Start-Process -FilePath $exe -WorkingDirectory $root; exit 0}}}; exit 2"
if not errorlevel 1 exit /b 0
where dotnet >nul 2>&1
if errorlevel 1 (
    echo .NET 8 SDK is required for the source launcher.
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

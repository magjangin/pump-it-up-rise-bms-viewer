@echo off
cd /d "%~dp0"
if exist "publish\PiuRiseBmsViewer.exe" (
    start "" "publish\PiuRiseBmsViewer.exe"
) else if exist "bin\Release\net10.0\PiuRiseBmsViewer.exe" (
    start "" "bin\Release\net10.0\PiuRiseBmsViewer.exe"
) else (
    dotnet run --project "PiuRiseBmsViewer.csproj" -c Release
)

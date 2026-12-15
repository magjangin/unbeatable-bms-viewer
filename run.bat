@echo off
cd /d "%~dp0"
if exist "publish\UnbeatableBmsViewer.exe" (
    start "" "publish\UnbeatableBmsViewer.exe"
) else if exist "bin\Release\net10.0\UnbeatableBmsViewer.exe" (
    start "" "bin\Release\net10.0\UnbeatableBmsViewer.exe"
) else (
    dotnet run --project "UnbeatableBmsViewer.csproj" -c Release
)

@echo off
chcp 65001 >nul
setlocal

echo Publishing FamilyGuard.Agent.Windows (Release^)...
dotnet publish "%~dp0FamilyGuard.Agent.Windows.csproj" -c Release -o "%~dp0publish"
if errorlevel 1 (
  echo [ERROR] publish failed.
  exit /b 1
)
echo.
echo [OK] Published to publish\. Next: run install.cmd as Administrator.
pause

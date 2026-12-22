@echo off
chcp 65001 >nul
setlocal

echo ============================================
echo  FamilyGuard Agent - install (needs ADMIN)
echo ============================================

net session >nul 2>&1
if errorlevel 1 (
  echo [ERROR] Please run as Administrator.
  exit /b 1
)

set "DIR=%~dp0"
set "EXE=%DIR%publish\FamilyGuard.Agent.Windows.exe"

if not exist "%EXE%" (
  echo [ERROR] %EXE% not found. Run publish.cmd first.
  exit /b 1
)

echo Stopping old service if present...
sc.exe stop FamilyGuardAgent >nul 2>&1
sc.exe delete FamilyGuardAgent >nul 2>&1

echo Creating service (LocalSystem, Automatic start)...
sc.exe create FamilyGuardAgent binPath= "%EXE%" start= auto obj= LocalSystem displayname= "FamilyGuard Agent"
if errorlevel 1 (
  echo [ERROR] sc.exe create failed.
  exit /b 1
)

echo Setting recovery: restart on failure (1s/2s/3s)...
sc.exe failure FamilyGuardAgent reset= 86400 actions= restart/1000/restart/2000/restart/3000

echo Starting service...
sc.exe start FamilyGuardAgent
if errorlevel 1 (
  echo [ERROR] sc.exe start failed. Check Event Viewer - Application - FamilyGuard.
  exit /b 1
)

echo.
echo [OK] Installed. The overlay should appear on your desktop.
echo Verify:  services.msc  -^>  FamilyGuard Agent (Running, Automatic, Log on as Local System)
echo Uninstall: run uninstall.cmd as Administrator.
pause

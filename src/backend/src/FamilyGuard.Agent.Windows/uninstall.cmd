@echo off
chcp 65001 >nul
setlocal

echo ============================================
echo  FamilyGuard Agent - uninstall (needs ADMIN)
echo ============================================

net session >nul 2>&1
if errorlevel 1 (
  echo [ERROR] Please run as Administrator.
  exit /b 1
)

set "DIR=%~dp0"
set "EXE=%DIR%publish\FamilyGuard.Agent.Windows.exe"
set "SVC=FamilyGuardAgent"
set "DATA=%ProgramData%\FamilyGuard"

echo Removing watchdog scheduled tasks...
schtasks /delete /tn "FamilyGuardAgentWatchdogBoot" /f >nul 2>&1
schtasks /delete /tn "FamilyGuardAgentWatchdogMinute" /f >nul 2>&1

echo Disabling service recovery...
sc.exe failure %SVC% reset= 0 actions= none >nul 2>&1

echo Restoring touch gestures...
if exist "%EXE%" "%EXE%" --restore-gestures >nul 2>&1

echo Stopping watchdog and agent processes...
taskkill /F /IM FamilyGuard.Watchdog.exe >nul 2>&1
taskkill /F /IM FamilyGuard.Agent.Windows.exe >nul 2>&1

echo Stopping and deleting service...
sc.exe stop %SVC% >nul 2>&1
sc.exe delete %SVC% >nul 2>&1
ping -n 2 127.0.0.1 >nul

echo Removing state files...
del /Q "%DATA%\overlay.pid" >nul 2>&1
del /Q "%DATA%\tray.pid" >nul 2>&1
del /Q "%DATA%\tray.log" >nul 2>&1
del /Q "%DATA%\tray-dialog-open.flag" >nul 2>&1
del /Q "%DATA%\parent-token.bin" >nul 2>&1
del /Q "%DATA%\watchdog.log" >nul 2>&1
del /Q "%DATA%\unlocked-until.txt" >nul 2>&1
del /Q "%DIR%publish\FamilyGuard.Watchdog.exe" >nul 2>&1

echo.
echo [OK] Uninstalled.
pause

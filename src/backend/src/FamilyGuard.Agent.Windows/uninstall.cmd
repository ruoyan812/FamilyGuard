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

echo Stopping overlay process...
taskkill /F /IM FamilyGuard.Agent.Windows.exe >nul 2>&1

echo Stopping and deleting service...
sc.exe stop FamilyGuardAgent >nul 2>&1
sc.exe delete FamilyGuardAgent >nul 2>&1

echo.
echo [OK] Uninstalled.
pause

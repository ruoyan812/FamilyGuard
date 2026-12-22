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
set "WATCHDOG=%DIR%publish\FamilyGuard.Watchdog.exe"
set "SVC=FamilyGuardAgent"
set "DATA=%ProgramData%\FamilyGuard"

if not exist "%EXE%" (
  echo [ERROR] %EXE% not found. Run publish.cmd first.
  exit /b 1
)

echo Preparing %DATA% ...
if not exist "%DATA%" mkdir "%DATA%"
icacls "%DATA%" /grant *S-1-5-32-545:(OI)(CI)M >nul 2>&1

echo Removing old watchdog tasks / processes...
schtasks /delete /tn "FamilyGuardAgentWatchdogBoot" /f >nul 2>&1
schtasks /delete /tn "FamilyGuardAgentWatchdogMinute" /f >nul 2>&1
taskkill /F /IM FamilyGuard.Watchdog.exe >nul 2>&1

echo Removing old service (recovery disabled first)...
sc.exe failure %SVC% reset= 0 actions= none >nul 2>&1
sc.exe stop %SVC% >nul 2>&1
taskkill /F /IM FamilyGuard.Agent.Windows.exe >nul 2>&1
ping -n 2 127.0.0.1 >nul
sc.exe delete %SVC% >nul 2>&1

echo Creating LocalSystem watchdog copy...
copy /Y "%EXE%" "%WATCHDOG%" >nul
if errorlevel 1 (
  echo [ERROR] Failed to create watchdog copy.
  exit /b 1
)

echo Creating service (LocalSystem, Automatic start, not stoppable)...
sc.exe create %SVC% binPath= "%EXE%" start= auto obj= LocalSystem displayname= "FamilyGuard Agent"
if errorlevel 1 (
  echo [ERROR] sc.exe create failed.
  exit /b 1
)

echo Setting recovery: restart on failure (1s/2s/3s)...
sc.exe failure %SVC% reset= 86400 actions= restart/1000/restart/2000/restart/3000

echo Creating SYSTEM watchdog scheduled tasks...
schtasks /create /tn "FamilyGuardAgentWatchdogBoot" /tr "\"%WATCHDOG%\" --watchdog" /sc onstart /ru SYSTEM /rl HIGHEST /f
if errorlevel 1 (
  echo [ERROR] Failed to create boot watchdog task.
  exit /b 1
)
schtasks /create /tn "FamilyGuardAgentWatchdogMinute" /tr "\"%WATCHDOG%\" --watchdog" /sc minute /mo 1 /ru SYSTEM /rl HIGHEST /f
if errorlevel 1 (
  echo [ERROR] Failed to create minute watchdog task.
  exit /b 1
)

echo Starting service...
sc.exe start %SVC%
if errorlevel 1 (
  echo [ERROR] sc.exe start failed. Check Event Viewer - Application - FamilyGuard.
  exit /b 1
)

echo Starting watchdog now...
schtasks /run /tn "FamilyGuardAgentWatchdogBoot" >nul 2>&1

echo.
echo [OK] Installed.
echo   - services.msc -^> FamilyGuard Agent: Running, Automatic, Stop button disabled.
echo   - End overlay in Task Manager: returns within 2s (service watchdog).
echo   - End service process: SCM restarts it; watchdog also checks every 2s.
echo   - End watchdog process: scheduled task restarts it within 1 minute.
echo Uninstall: run uninstall.cmd as Administrator.
pause

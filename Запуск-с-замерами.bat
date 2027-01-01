@echo off
setlocal
cd /d "%~dp0bin" || goto missing
set "ide=%CD%\PascalABCNET.exe"
if not exist "%ide%" goto missing
set "PABC_FRAMEWORK_TIMING=%TEMP%\framework-dot-%RANDOM%-%RANDOM%.log"
echo IDE: "%ide%"
for %%F in ("%ide%") do echo EXE timestamp: %%~tF
echo Log: "%PABC_FRAMEWORK_TIMING%"
echo IDE: "%ide%">"%PABC_FRAMEWORK_TIMING%"
if not exist "%PABC_FRAMEWORK_TIMING%" goto failed
for %%F in ("%ide%") do echo EXE timestamp: %%~tF>>"%PABC_FRAMEWORK_TIMING%"
set "PABC_FRAMEWORK_PREWARM=0"
echo ==== 1. Normal ====>>"%PABC_FRAMEWORK_TIMING%"
echo 1/2 Normal. Start in .NET 10, switch to Framework, type a. and close IDE.
start "" /wait "%ide%"
set "PABC_FRAMEWORK_PREWARM=1"
echo ==== 2. Prewarm ====>>"%PABC_FRAMEWORK_TIMING%"
echo 2/2 Prewarm. Repeat the same steps.
start "" /wait "%ide%"
findstr /c:"dot key" "%PABC_FRAMEWORK_TIMING%" >nul || echo No Framework dot recorded. Check the IDE build and active platform.
start "" notepad.exe "%PABC_FRAMEWORK_TIMING%"
pause
exit /b
:missing
echo Missing "%~dp0bin\PascalABCNET.exe"
pause
exit /b 1
:failed
echo Cannot write "%PABC_FRAMEWORK_TIMING%"
pause
exit /b 1

dotnet build -c Release PascalABCNET.sln -p:PABCNET_LEGACY_ONLY=true

@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

cd ReleaseGenerators
..\bin\pabcnetc RebuildStandartModules.pas /rebuild /noconsole /pcuonly

cd ..\bin
pabcnetc PcuTester.pas /noconsole
PcuTester.exe
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
cd ..

GOTO EXIT

:ERROR
if not defined CI pause
exit /b 1

:EXIT
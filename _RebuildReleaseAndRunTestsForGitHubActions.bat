dotnet build -c Release PascalABCNET.sln -p:PABCNET_LEGACY_ONLY=true

@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

call _BuildLegacyTestRunner.bat
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

cd ReleaseGenerators
..\bin\pabcnetc RebuildStandartModules.pas /rebuild /noconsole /pcuonly

cd ..\bin
pabcnetc PcuDiffTester.pas /noconsole
PcuDiffTester.exe
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

cd ../ReleaseGenerators
rem Удаляем pcu для SPython модулей, чтобы не применять /rebuild
del "..\bin\Lib\SPython\*.pcu" /q
..\bin\pabcnetc RebuildStandartModulesSPython.pas /noconsole /pcuonly

@IF %ERRORLEVEL% NEQ 0 GOTO ERROR


cd PABCRtl
..\..\bin\pabcnetc PABCRtl.pas /rebuild /noconsole
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\sn.exe -Vr PABCRtl.dll
..\sn.exe -R PABCRtl.dll KeyPair.snk
..\sn.exe -Vu PABCRtl.dll
copy PABCRtl.dll ..\..\bin\Lib

cd ..
ExecHide.exe gacutil.exe /u PABCRtl
ExecHide.exe gacutil.exe /i ..\bin\Lib\PABCRtl.dll

..\bin\pabcnetc RebuildStandartModules.pas /rebuild /noconsole /pcuonly

rem Удаляем pcu для SPython модулей, чтобы не применять /rebuild
del "..\bin\Lib\SPython\*.pcu" /q
..\bin\pabcnetc RebuildStandartModulesSPython.pas /noconsole /pcuonly

@IF %ERRORLEVEL% NEQ 0 GOTO ERROR


cd ..\TestSuite
REM MPGORunner.exe
..\bin\TestRunner.exe 1 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\bin\TestRunner.exe 2 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\bin\TestRunner.exe 3 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\bin\TestRunner.exe 4 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\bin\TestRunner.exe 5 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\bin\TestRunner.exe 6 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

cd ..\TestSuiteAdditionalLanguages\SPythonTests
..\..\bin\TestRunner.exe 1 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\..\bin\TestRunner.exe 2 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\..\bin\TestRunner.exe 3 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\..\bin\TestRunner.exe 4 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\..\bin\TestRunner.exe 5 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR
..\..\bin\TestRunner.exe 6 1
@IF %ERRORLEVEL% NEQ 0 GOTO ERROR

rem Repository-content validation is a separate GitHub Actions step.
cd ..\..

GOTO EXIT

:ERROR
PAUSE

:EXIT

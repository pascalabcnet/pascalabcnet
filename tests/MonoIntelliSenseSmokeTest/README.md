# Mono IntelliSense smoke test

Build the test against an existing Mono Linux distribution from the repository root.
The output goes beside the distribution DLLs so the test uses the same language
plugins and standard library as the Linux IDE.

```powershell
dotnet build .\tests\MonoIntelliSenseSmokeTest -c Release -p:PabcBinDir=D:/PABC_GIT/Release/PascalABCNETLinux -o .\Release\PascalABCNETLinux
```

In the Linux distribution directory, run:

```bash
mono MonoIntelliSenseSmokeTest.exe
```

Expected output: `PASS: IntelliSense built a Pascal model.` The test needs no GUI
or Pascal compiler subprocess. A failed analysis prints the conversion exception
when available and returns a nonzero exit code.

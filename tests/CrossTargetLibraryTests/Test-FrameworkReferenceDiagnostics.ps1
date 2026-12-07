[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$compiler = Join-Path $repo 'bin\pabcnetcclear.exe'
$ilasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\ilasm.exe'
foreach ($tool in @($compiler, $ilasm)) {
    if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Missing $tool" }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('pabc-reference-diagnostics-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Push-Location $work
try {
    function New-Fixture($name, $externalAssembly, $typeDeclaration) {
        $il = @"
.assembly extern mscorlib {}
$externalAssembly
.assembly $name {}
.module $name.dll
$typeDeclaration
{}
"@
        [IO.File]::WriteAllText((Join-Path $work "$name.il"), $il)
        & $ilasm /dll "/output=$name.dll" "$name.il"
        if ($LASTEXITCODE -ne 0) { throw "Could not assemble $name" }
    }

    $standard = '.assembly extern netstandard { .publickeytoken = (CC 7B 13 FF CD 2D DD 51) .ver 2:1:0:0 }'
    New-Fixture 'RequiresStandard21' $standard '.class public abstract Standard21Type extends [mscorlib]System.Object implements [netstandard]System.IAsyncDisposable'
    $missing = 'PabcMissingDiagnosticFixtureDependency'
    New-Fixture 'RequiresMissingDependency' ".assembly extern $missing { .ver 1:0:0:0 }" ".class public MissingType extends [$missing]FixtureBase"

    foreach ($case in @(
        @{ Name = 'RequiresStandard21'; Detail = '.NET Standard 2.1' },
        @{ Name = 'RequiresMissingDependency'; Detail = $missing }
    )) {
        $name = $case.Name
        $source = @"
program Probe;
{`$reference '$name.dll'}
begin end.
"@
        [IO.File]::WriteAllText((Join-Path $work 'Probe.pas'), $source)
        $result = & $compiler (Join-Path $work 'Probe.pas')
        $exitCode = $LASTEXITCODE
        $diagnostic = $result | Where-Object { $_ -match '^\[2,\d+\] Probe\.pas:' } | Select-Object -First 1
        if ($exitCode -eq 0 -or -not $diagnostic -or
            -not $diagnostic.Contains("$name.dll") -or -not $diagnostic.Contains($case.Detail)) {
            throw "Expected a diagnostic for $name at the reference directive: $($result -join [Environment]::NewLine)"
        }
        Write-Host "PASS: $name reports the loader problem on line 2"
    }
}
finally {
    Pop-Location
    $resolved = Get-Item -LiteralPath $work
    if ($resolved.FullName -eq $work -and -not ($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}

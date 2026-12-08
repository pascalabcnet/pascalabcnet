[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$compiler = Join-Path $root 'bin\pabcnetcclear.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Missing $compiler" }

$work = Join-Path ([IO.Path]::GetTempPath()) ('pabc-generic-array-boxing-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
foreach ($file in @('BoxingFixture.pas', 'BoxingProbe.pas')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $work
}

function Invoke-BoxingProbe([string]$phase) {
    $out = Join-Path $work $phase
    New-Item -ItemType Directory -Path $out | Out-Null
    $ErrorActionPreference = 'Continue'
    $compile = @(& $compiler 'BoxingProbe.pas' $out 2>&1)
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAIL $($phase): compiler exit $LASTEXITCODE"
        $compile | ForEach-Object { Write-Host $_ }
        return $false
    }
    $run = @(& (Join-Path $out 'BoxingProbe.exe') 2>&1)
    if ($LASTEXITCODE -ne 0 -or $run -notcontains 'BOX_OK') {
        Write-Host "FAIL $($phase): program exit $LASTEXITCODE"
        $run | ForEach-Object { Write-Host $_ }
        return $false
    }
    Write-Host "PASS $($phase): BOX_OK"
    return $true
}

Push-Location $work
try {
    $sourcePassed = Invoke-BoxingProbe 'source'
    if (-not (Test-Path -LiteralPath (Join-Path $work 'BoxingFixture.pcu') -PathType Leaf)) {
        throw "The source compilation did not produce BoxingFixture.pcu. Files: $work"
    }
    # Во втором процессе сделать исходник модуля недоступным для компилятора.
    Move-Item -LiteralPath (Join-Path $work 'BoxingFixture.pas') -Destination (Join-Path $work 'BoxingFixture.pas.hidden')
    $pcuPassed = Invoke-BoxingProbe 'pcu'
    if (-not ($sourcePassed -and $pcuPassed)) { throw "Generic array boxing regression. Files: $work" }
}
finally { Pop-Location }

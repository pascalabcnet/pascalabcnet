[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$SkipBuild,
    [switch]$DeveloperLayout
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'build-net10-runtime.ps1') -Configuration $Configuration -DeveloperLayout:$DeveloperLayout }
& (Join-Path $PSScriptRoot 'assert-net10-runtime.ps1') -Configuration $Configuration -DeveloperLayout:$DeveloperLayout
$runtime = Join-Path $repositoryRoot 'bin-net10'
$lib = [IO.Path]::GetFullPath((Join-Path $runtime 'Lib'))
if ($lib -ne (Join-Path $repositoryRoot 'bin-net10\Lib')) { throw "Unsafe standard-unit directory: $lib" }
if (-not $DeveloperLayout) {
    # Keep the distribution build's clean cache behavior.
    Get-ChildItem -LiteralPath $lib -Recurse -File -Filter '*.pcu' | Remove-Item -Force
}
$generator = Join-Path $repositoryRoot 'ReleaseGenerators'
$name = 'RebuildStandartModulesNet10'
Push-Location $generator
try {
    $compileArguments = @("$name.pas", '/pcuonly')
    if ($DeveloperLayout) { $compileArguments += '/rebuild' }
    & dotnet (Join-Path $runtime 'pabcnetcclear.dll') @compileArguments
    if ($LASTEXITCODE -ne 0) { throw "Modern standard-unit rebuild failed: $LASTEXITCODE" }
}
finally { Pop-Location }
& (Join-Path $PSScriptRoot 'assert-net10-runtime.ps1') -Configuration $Configuration -RequireCompiledUnits -DeveloperLayout:$DeveloperLayout
foreach ($suffix in @('.exe', '.exe.config', '.pdb', '.runtimeconfig.json')) {
    $generated = Join-Path $generator ($name + $suffix)
    if (Test-Path -LiteralPath $generated) { Remove-Item -LiteralPath $generated -Force }
}
Write-Host 'Modern standard modules rebuilt successfully.'

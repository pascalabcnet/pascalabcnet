$ErrorActionPreference = 'Stop'

$out = Join-Path $PSScriptRoot 'out'
dotnet pack (Join-Path $PSScriptRoot 'SampleLib\SampleLib.csproj') -c Release -o $out -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet pack failed.' }

Get-ChildItem $out -Filter *.nupkg | Select-Object -ExpandProperty FullName
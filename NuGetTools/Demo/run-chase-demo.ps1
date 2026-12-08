$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Console]::OutputEncoding

$demo = $PSScriptRoot
$root = Split-Path (Split-Path $demo -Parent) -Parent
$index = 'http://127.0.0.1:5555/v3/index.json'
$apiKey = 'PABC-LOCAL-KEY'
$cli = Join-Path $root 'NuGetTools\PabcNuGet.Cli\bin\Release\net10.0\PabcNuGet.Cli.dll'
$packager = Join-Path $root 'NuGetTools\PabcNuGet.Packager\bin\Release\net10.0\PabcNuGet.Packager.dll'
$compiler = Join-Path $root 'bin-net10\pabcnetcclear.exe'
$libProject = Join-Path $demo 'ChaseCipher\ChaseCipher.csproj'
$testProject = Join-Path $demo 'ChaseCipher.Tests\ChaseCipher.Tests.csproj'
$lib = Join-Path $demo 'ChaseCipher\bin\Release\net10.0\ChaseCipher.dll'
$nupkg = Join-Path $demo 'ChaseCipher.1.0.0.nupkg'

function Invoke-Dotnet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') завершился с кодом $LASTEXITCODE"
    }
}

Write-Host '0. Проверка BaGet...'
try {
    Invoke-RestMethod $index -TimeoutSec 3 | Out-Null
    Write-Host "   Сервер доступен: $index"
}
catch {
    Write-Host '   Сервер не запущен, запускаем baget.ps1...'
    & (Join-Path $root 'NuGetTools\baget-local\baget.ps1')
}

Write-Host '1. Сборка инструментов...'
Invoke-Dotnet @('build', (Join-Path $root 'NuGetTools\PabcNuGet.slnx'), '-c', 'Release', '-v', 'q', '--nologo')

Write-Host '2. Сборка библиотеки и тесты...'
Invoke-Dotnet @('build', $libProject, '-c', 'Release', '-v', 'q', '--nologo')
Invoke-Dotnet @('run', '--project', $testProject, '-c', 'Release', '-v', 'q', '--nologo')

Write-Host '3. Упаковка библиотеки...'
Push-Location $demo
try {
    Invoke-Dotnet @($packager, $lib, 'ChaseCipher', '1.0.0', 'PascalABC.NET', 'Шифр Чейза для демонстрации локального NuGet.', 'net10.0')
}
finally {
    Pop-Location
}

Write-Host '4. Публикация в BaGet...'
$pushOutput = cmd /c "dotnet `"$cli`" push `"$nupkg`" --source `"$index`" --api-key `"$apiKey`" 2>&1"
$pushCode = $LASTEXITCODE
$pushText = ($pushOutput | Out-String).Trim()
Write-Host $pushText
if ($pushCode -ne 0) {
    if ($pushText -match '409') {
        Write-Host '   Пакет уже опубликован (409) - продолжаем.'
    }
    else {
        throw "Публикация не удалась: $pushText"
    }
}

Write-Host '5. Поиск и версии через CLI...'
Invoke-Dotnet @($cli, 'versions', 'ChaseCipher', '--source', $index)
Invoke-Dotnet @($cli, 'search', 'ChaseCipher', '--source', $index)

Write-Host '6. Компиляция и запуск demo-chase.pas на чистом кеше...'
Remove-Item (Join-Path $demo '.cache') -Recurse -Force -ErrorAction SilentlyContinue
$env:NUGET_PACKAGES = Join-Path $demo '.cache'
Push-Location $demo
try {
    & $compiler demo-chase.pas
    if ($LASTEXITCODE -ne 0) {
        throw "Компилятор завершился с кодом $LASTEXITCODE"
    }
    $output = & dotnet (Join-Path $demo 'demo-chase.exe') | Out-String
    Write-Host $output.Trim()
}
finally {
    Pop-Location
}
$demoText = ($output | Out-String).Trim()

if (-not $demoText.Contains('ODBPNO') -or -not $demoText.Contains('LCφλPCU')) {
    throw "Неожиданный вывод demo-chase.exe: $demoText"
}

Write-Host 'ИТОГ: демо пройдено.'

param([switch]$Stop)

$ErrorActionPreference = 'Stop'

# Server sources and data live next to the repo, never inside it.
# Override with BAGET_HOME (sources) and BAGET_DATA (data).
$parent = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$source = if ($env:BAGET_HOME) { $env:BAGET_HOME } else { Join-Path $parent 'BaGet' }
$data = if ($env:BAGET_DATA) { $env:BAGET_DATA } else { Join-Path $parent 'BaGetData' }
$app = Join-Path $data 'app'
$pidFile = Join-Path $data 'baget.pid'
$index = 'http://127.0.0.1:5555/v3/index.json'
$apiKey = 'PABC-LOCAL-KEY'
$pin = '5a8502ca4e3b21acd369d4a98c2529dac2d81cfe'
$repoUrl = 'https://github.com/loic-sharma/BaGet.git'
$patch = Join-Path $PSScriptRoot 'baget.patch'

if ($Stop) {
    if (-not (Test-Path $pidFile)) { 'BaGet is not running (no PID file).'; exit 0 }
    $serverPid = [int](Get-Content $pidFile)
    $proc = Get-Process -Id $serverPid -ErrorAction SilentlyContinue
    if ($proc -and $proc.ProcessName -ne 'BaGet') {
        "PID $serverPid is not BaGet; removing stale PID file."
        Remove-Item $pidFile -Force
        exit 0
    }
    Stop-Process -Id $serverPid -Force -ErrorAction SilentlyContinue
    Remove-Item $pidFile -Force
    "BaGet stopped (PID $serverPid)."
    exit 0
}

New-Item -ItemType Directory -Force -Path $data | Out-Null

if (-not (Test-Path $source)) {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'git not found; install Git to bootstrap BaGet.'
    }
    "Cloning BaGet $pin to $source ..."
    git clone $repoUrl $source
    if ($LASTEXITCODE -ne 0) {
        Remove-Item $source -Recurse -Force -ErrorAction SilentlyContinue
        throw 'BaGet clone failed.'
    }
    git -C $source checkout --detach $pin
    if ($LASTEXITCODE -ne 0) {
        Remove-Item $source -Recurse -Force -ErrorAction SilentlyContinue
        throw "BaGet checkout $pin failed."
    }
    if (Test-Path $patch) {
        git -C $source apply $patch
        if ($LASTEXITCODE -ne 0) {
            Remove-Item $source -Recurse -Force -ErrorAction SilentlyContinue
            throw 'BaGet patch failed.'
        }
    }
}

if (-not (Test-Path (Join-Path $app 'BaGet.exe'))) {
    "Publishing BaGet (netcoreapp3.1, self-contained) to $app ..."
    # shortcut: upstream BaGet targets EOL netcoreapp3.1, so publish self-contained
    # instead of installing runtime 3.1; NU1605 is an unused Azure provider conflict.
    dotnet publish (Join-Path $source 'src\BaGet\BaGet.csproj') -c Release -r win-x64 `
        --self-contained true -o $app -p:NoWarn=NU1605 -v q --nologo
    if (-not (Test-Path (Join-Path $app 'BaGet.exe'))) { throw 'BaGet publish failed.' }
}

if (Test-Path $pidFile) {
    $oldPid = [int](Get-Content $pidFile)
    if (Get-Process -Id $oldPid -ErrorAction SilentlyContinue) {
        "BaGet is already running (PID $oldPid): $index"
        exit 0
    }
}

$env:ASPNETCORE_URLS = 'http://127.0.0.1:5555'
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ApiKey = $apiKey
$env:Storage__Type = 'FileSystem'
# BaGet adds its own "packages" prefix under this root.
$env:Storage__Path = $data
$env:Database__Type = 'Sqlite'
$env:Database__ConnectionString = 'Data Source=' + (Join-Path $data 'baget.db')
$env:Search__Type = 'Database'

$process = Start-Process (Join-Path $app 'BaGet.exe') -WorkingDirectory $app `
    -RedirectStandardOutput (Join-Path $data 'baget.log') `
    -RedirectStandardError (Join-Path $data 'baget.err.log') -PassThru
$process.Id | Set-Content $pidFile

for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    try { Invoke-RestMethod $index -TimeoutSec 2 | Out-Null; break } catch {}
    if ($process.HasExited) { break }
}

if (-not $process.HasExited -and (Test-Path $pidFile)) {
    "BaGet started (PID $($process.Id))."
    "  Index:  $index"
    "  ApiKey: $apiKey"
} else {
    Get-Content (Join-Path $data 'baget.log') -Tail 20
    Get-Content (Join-Path $data 'baget.err.log') -Tail 20
    throw 'BaGet failed to start.'
}
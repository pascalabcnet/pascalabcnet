param([string]$IdeDirectory = (Join-Path $PSScriptRoot '..\bin'))

$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath $IdeDirectory).Path
$exe = Join-Path $directory 'PascalABCNET.exe'
if (!(Test-Path -LiteralPath $exe)) { throw "Missing $exe" }
$log = Join-Path $env:TEMP ("PABC-hints-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
$start = New-Object System.Diagnostics.ProcessStartInfo
$start.FileName = $exe
$start.WorkingDirectory = $directory
$start.UseShellExecute = $false
$start.EnvironmentVariables['PABC_LSP_TIMING'] = $log
$start.EnvironmentVariables['PABC_INTELLISENSE_LOG'] = '1'
Write-Host "IDE log: $log"
Write-Host "Request trace: $log.server.log"
Write-Host "Server logs: $env:LOCALAPPDATA\PascalABC.NET\Logs"
$process = [System.Diagnostics.Process]::Start($start)
try { $process.WaitForExit() } finally { $process.Dispose() }
if (Test-Path -LiteralPath $log) {
    Get-Content -LiteralPath $log | Where-Object { $_ -match 'total=(\d+)' -and [int]$Matches[1] -ge 500 }
    Write-Host "Full log: $log"
} else {
    Write-Warning 'No hint requests recorded. Check the plugin version and the selected .NET 10 platform.'
}

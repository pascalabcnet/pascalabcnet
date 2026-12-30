[CmdletBinding()]
param(
    [string]$RuntimeDirectory = '',
    [ValidateSet('Debug', 'Release')][string]$Configuration,
    [switch]$RequireCompiledUnits,
    [switch]$DeveloperLayout,
    [string]$SharedSourceDirectory,
    [hashtable]$ResolvedFiles
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-RuntimeHash([string]$Path) {
    # Do not depend on PowerShell module auto-loading when invoked from cmd/NSIS.
    $stream = [IO.File]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '') }
    finally { $sha.Dispose(); $stream.Dispose() }
}

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $RuntimeDirectory) { $RuntimeDirectory = Join-Path $repositoryRoot 'bin-net10' }
$RuntimeDirectory = [IO.Path]::GetFullPath($RuntimeDirectory)
$manifest = Get-Content -LiteralPath (Join-Path $RuntimeDirectory 'net10-runtime.manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$sharedSources = $null -ne $manifest.PSObject.Properties['sharedLibrarySources'] -and $manifest.sharedLibrarySources
$sourcesInLibSource = $null -ne $manifest.PSObject.Properties['sourcesInLibSource'] -and $manifest.sourcesInLibSource
if ($sharedSources -and -not $DeveloperLayout -and -not $sourcesInLibSource) {
    throw 'Build the .NET 10 runtime without -DeveloperLayout before exporting it.'
}
if ($Configuration -and $manifest.configuration -ne $Configuration) {
    throw "Expected $Configuration runtime, found $($manifest.configuration). Prepare it first."
}
$libraryRoot = Join-Path $repositoryRoot 'LibSource'
$listed = @{}
foreach ($file in $manifest.files) {
    $path = [IO.Path]::GetFullPath((Join-Path $RuntimeDirectory $file.path))
    if (-not $path.StartsWith($RuntimeDirectory + '\', [StringComparison]::OrdinalIgnoreCase) -or $listed.ContainsKey($file.path)) {
        throw "Invalid runtime manifest path: $($file.path)"
    }
    $listed[$file.path] = $true
    if ($sourcesInLibSource -and $file.path.StartsWith('Lib\') -and [IO.Path]::GetExtension($file.path) -in @('.pas', '.pys', '.vb')) {
        $relative = $file.path.Substring(4)
        if ($relative -match '(^|[\\/])\.\.([\\/]|$)' -or [IO.Path]::IsPathRooted($relative)) {
            throw "Invalid runtime manifest path: $($file.path)"
        }
        $path = Join-Path $libraryRoot "Targets\net10\$relative"
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $path = Join-Path $libraryRoot $relative }
    }
    if ((Get-RuntimeHash $path) -ne $file.sha256) {
        throw "Runtime changed after preparation: $path. Prepare it again."
    }
    if ($null -ne $ResolvedFiles) { $ResolvedFiles[$file.path] = $path }
}
foreach ($entry in @('pabcnetc', 'pabcnetcclear', 'PABCCompilerController', 'PABCCompilerWorker', 'PascalABCNet.LanguageServer')) {
    foreach ($suffix in @('.dll', '.deps.json', '.runtimeconfig.json')) {
        if (-not $listed.ContainsKey($entry + $suffix)) { throw "Missing runtime entry: $entry$suffix" }
    }
}
foreach ($library in @('Compiler.dll', 'TreeConverter.dll', 'NETGenerator.dll', 'CodeCompletion.dll', 'PascalABCNet.LanguageServices.dll', 'PascalABCNet.LanguageServer.PluginApi.dll')) {
    if (-not $listed.ContainsKey($library)) { throw "Missing runtime library: $library" }
}
if ($RequireCompiledUnits) {
    # The bootstrap source, not a second hard-coded list, defines the required base PCUs.
    $bootstrap = Get-Content -LiteralPath (Join-Path $repositoryRoot 'ReleaseGenerators\RebuildStandartModulesNet10.pas') -Raw -Encoding UTF8
    $uses = [regex]::Match($bootstrap, '(?is)\buses\s+([^;]+);')
    if (-not $uses.Success) { throw 'Cannot read the modern standard-unit bootstrap.' }
    foreach ($module in $uses.Groups[1].Value.Split(',')) {
        $name = $module.Trim()
        if ($name -notmatch '^\w+$') { throw "Invalid standard module: $name" }
        $hasSource = $listed.ContainsKey("Lib\$name.pas") -or $listed.ContainsKey("LibSource\$name.pas")
        $sourceDirectory = if ($sharedSources) { Join-Path $repositoryRoot 'LibSource' } else { $SharedSourceDirectory }
        if ($sourceDirectory) {
            $hasSource = (Test-Path -LiteralPath (Join-Path $sourceDirectory "Targets\net10\$name.pas") -PathType Leaf) -or
                (Test-Path -LiteralPath (Join-Path $sourceDirectory "$name.pas") -PathType Leaf)
        }
        if (-not $hasSource) {
            throw "Invalid or unlisted standard module: $name"
        }
        $pcu = Join-Path $RuntimeDirectory "Lib\$name.pcu"
        if (-not (Test-Path -LiteralPath $pcu -PathType Leaf) -or (Get-Item -LiteralPath $pcu).Length -eq 0) {
            throw "Missing standard PCU: $pcu. Rebuild the modern standard modules first."
        }
    }
}
Write-Host "Prepared .NET 10 runtime verified: $RuntimeDirectory"

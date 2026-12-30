[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$DeveloperLayout,
    [switch]$KeepCompiledUnits
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-Sha256Hex([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $sha256 = [Security.Cryptography.SHA256]::Create()
        try {
            return ([BitConverter]::ToString($sha256.ComputeHash($stream))).Replace('-', '')
        }
        finally {
            $sha256.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }
}

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$destination = Join-Path $repositoryRoot 'bin-net10'
# Build in a fresh directory: never distribute leftovers from a developer's bin.
$stageParent = Join-Path $repositoryRoot '.codex-build\net10-runtime'
$stage = Join-Path $stageParent ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
# Keep the selected configuration for transitive projects outside the solution.
& dotnet build (Join-Path $repositoryRoot 'Net10Runtime.slnx') `
    --configuration $Configuration -p:TargetFramework=net10.0 -p:PABCNET_LEGACY_ONLY=false `
    -p:ShouldUnsetParentConfigurationAndPlatform=false `
    "-p:OutputPath=$stage\" -p:AppendTargetFrameworkToOutputPath=false `
    -p:SatelliteResourceLanguages=ru --disable-build-servers -m:1 --nologo
if ($LASTEXITCODE -ne 0) { throw 'Unified .NET 10 runtime build failed.' }
& (Join-Path $PSScriptRoot 'clean-net10-runtime-resources.ps1') -RuntimeDirectory $stage

# The console projects also copy local bin assets. Replace these generated copies
# with versioned runtime sources, excluding legacy binaries and compiled units.
foreach ($directory in @('Lib', 'Lng')) {
    $generated = [IO.Path]::GetFullPath((Join-Path $stage $directory))
    if (-not $generated.StartsWith($stage + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unsafe staging path: $generated"
    }
    if (Test-Path -LiteralPath $generated) { Remove-Item -LiteralPath $generated -Recurse -Force }
}
$savedConsoleOutputEncoding = [Console]::OutputEncoding
try {
    # Windows PowerShell 5.1 otherwise decodes Git's UTF-8 output using the
    # active OEM code page and corrupts tracked non-ASCII file names.
    [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
    $assets = @(& git -c core.quotepath=false -C $repositoryRoot ls-files -- bin/Lib bin/Lng LibSource)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list versioned runtime assets.' }
}
finally {
    [Console]::OutputEncoding = $savedConsoleOutputEncoding
}
$runtimeAssets = @{}
$targetSourcePrefix = 'LibSource/Targets/net10/'
foreach ($asset in $assets) {
    $extension = [IO.Path]::GetExtension($asset)
    if ($extension -in @('.pcu', '.dll', '.exe', '.pdb')) { continue }
    if ($asset.StartsWith('LibSource/')) {
        if ($asset.StartsWith('LibSource/Targets/')) { continue }
        if ($DeveloperLayout -and $extension -notin @('.pas', '.pys', '.vb')) { continue }
        $relativePath = 'Lib/' + $asset.Substring('LibSource/'.Length)
    }
    else {
        $relativePath = $asset.Substring(4)
        if ($relativePath.StartsWith('Lib/') -and $extension -in @('.pas', '.pys', '.vb')) {
            if ($DeveloperLayout) { continue }
            # Also accept the relocated file while the old path is still in the Git index.
            $relocated = 'LibSource/' + $relativePath.Substring(4)
            if (Test-Path -LiteralPath (Join-Path $repositoryRoot $relocated) -PathType Leaf) { $runtimeAssets[$relativePath] = $relocated; continue }
        }
    }
    $runtimeAssets[$relativePath] = $asset
}
foreach ($asset in $assets) {
    if ($asset.StartsWith($targetSourcePrefix) -and [IO.Path]::GetExtension($asset) -in @('.pas', '.pys', '.vb')) {
        $runtimeAssets['Lib/' + $asset.Substring($targetSourcePrefix.Length)] = $asset
    }
}
$librarySources = @()
foreach ($relativePath in $runtimeAssets.Keys) {
    $asset = $runtimeAssets[$relativePath]
    # В манифесте остаётся путь внутри комплекта, а не путь на машине разработчика.
    if ($asset.StartsWith('LibSource/') -and [IO.Path]::GetExtension($asset) -in @('.pas', '.pys', '.vb')) {
        $librarySources += [ordered]@{ path = $relativePath.Replace('/', '\'); sha256 = Get-Sha256Hex (Join-Path $repositoryRoot $asset) }
        continue
    }
    $target = Join-Path $stage $relativePath
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repositoryRoot $asset) -Destination $target -Force
}
Get-ChildItem -LiteralPath $stage -Recurse -File -Filter '*.pdb' | Remove-Item -Force
foreach ($entry in @('pabcnetc', 'pabcnetcclear', 'PABCCompilerController', 'PABCCompilerWorker', 'PascalABCNet.LanguageServer')) {
    foreach ($suffix in @('.dll', '.deps.json', '.runtimeconfig.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $stage ($entry + $suffix)))) {
            throw "Missing runtime entry: $entry$suffix"
        }
    }
}
foreach ($library in @('CodeCompletion.dll', 'PascalABCNet.LanguageServices.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $stage $library))) {
        throw "Missing IntelliSense library: $library"
    }
}
foreach ($forbidden in @('NetMQ.dll', 'AsyncIO.dll', 'NaCl.dll')) {
    if (@(Get-ChildItem -LiteralPath $stage -Recurse -File -Filter $forbidden).Count) {
        throw "Unexpected transport dependency: $forbidden"
    }
}
$files = @(Get-ChildItem -LiteralPath $stage -Recurse -File | ForEach-Object {
    [ordered]@{ path = $_.FullName.Substring($stage.Length + 1); sha256 = Get-Sha256Hex $_.FullName }
})
New-Item -ItemType Directory -Path $destination -Force | Out-Null
& (Join-Path $PSScriptRoot 'clean-net10-runtime-resources.ps1') -RuntimeDirectory $destination
foreach ($file in $librarySources) {
    $target = Join-Path $destination $file.path
    # Удаляем только совпадающие копии из прежней раскладки.
    if (Test-Path -LiteralPath $target -PathType Leaf) {
        $item = Get-Item -LiteralPath $target -Force
        while ($item -and $item.FullName -ne $repositoryRoot) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $($item.FullName)" }
            $item = if ($item -is [IO.DirectoryInfo]) { $item.Parent } else { $item.Directory }
        }
        if ((Get-Sha256Hex $target) -eq $file.sha256) {
            Remove-Item -LiteralPath $target -Force
        } else {
            Write-Warning "Preserved differing file: $target"
        }
    }
    if (-not $DeveloperLayout -and -not $KeepCompiledUnits -and [IO.Path]::GetExtension($target) -eq '.pas') {
        # Standard PCUs are compiler caches, not user sources. A unified rebuild
        # must not reuse units produced by an earlier compiler/source snapshot.
        $pcu = [IO.Path]::ChangeExtension($target, '.pcu')
        if (Test-Path -LiteralPath $pcu) { Remove-Item -LiteralPath $pcu -Force }
    }
}
foreach ($file in $files) {
    $target = Join-Path $destination $file.path
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $stage $file.path) -Destination $target -Force
}
# Do not delete unrelated developer files from bin-net10. The manifest defines
# the authoritative kit and prevents those files entering exported packages.
$manifest = [ordered]@{ configuration = $Configuration; files = $files }
if ($DeveloperLayout) { $manifest.sharedLibrarySources = $true }
else {
    $manifest.sourcesInLibSource = $true
    # Keep the IDE's shared-source layout while also listing sources for packaging.
    $previous = Join-Path $destination 'net10-runtime.manifest.json'
    if ($KeepCompiledUnits -and (Test-Path -LiteralPath $previous)) {
        $old = Get-Content -LiteralPath $previous -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($old.PSObject.Properties['sharedLibrarySources'] -and $old.sharedLibrarySources) {
            $manifest.sharedLibrarySources = $true
        }
    }
    $manifest.files = $files + $librarySources
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $destination 'net10-runtime.manifest.json') -Encoding UTF8
Write-Host "Unified .NET 10 runtime: $destination"

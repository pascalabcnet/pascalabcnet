[CmdletBinding()]
param(
    [string]$OutputFile = '',
    [switch]$StageOnly,
    [string]$NsisCompiler = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$generators = Join-Path $repositoryRoot 'ReleaseGenerators'
& (Join-Path $PSScriptRoot 'assert-net10-runtime.ps1') -Configuration Release -RequireCompiledUnits
$plugin = Join-Path $repositoryRoot 'bin\CompileNet10Plugin.dll'
if (-not (Test-Path -LiteralPath $plugin -PathType Leaf)) { throw 'Prepare the IDE plugin before packaging.' }

# The compiler payload comes from the manifest and prepared PCUs; PT4 is copied separately.
# Never File /r the developer bin-net10 directory.
$stage = Join-Path $repositoryRoot ('.codex-build\net10-ide-installer\' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$kit = Join-Path $stage 'Net10'
& (Join-Path $PSScriptRoot 'export-net10-runtime.ps1') -Destination $kit -IncludeCompiledUnits -OmitLibrarySources
$libraryRoot = Join-Path $repositoryRoot 'LibSource'
$sharedSources = Join-Path $stage 'LibSource'
$sourceExtensions = @('.pas', '.pys', '.vb')
foreach ($source in Get-ChildItem -LiteralPath $libraryRoot -Recurse -File) {
    if ($source.Extension -notin $sourceExtensions) { continue }
    $relative = $source.FullName.Substring($libraryRoot.Length + 1)
    if ($relative.StartsWith('Targets\') -and $relative -notmatch '^Targets\\(netframework|net10)\\') { continue }
    $destination = Join-Path $sharedSources $relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath $source.FullName -Destination $destination -Force
}
& (Join-Path $PSScriptRoot 'assert-net10-runtime.ps1') -RuntimeDirectory $kit -RequireCompiledUnits -SharedSourceDirectory $sharedSources
$pt4Source = Join-Path $generators 'PT4'
if (-not (Test-Path -LiteralPath (Join-Path $pt4Source 'xpt4pabc2.dll') -PathType Leaf)) {
    throw "Missing PT4 distribution: $pt4Source"
}
# PT4.pcu resolves native imports relative to the modern compiler's system directory.
# Keep the ordinary INSTDIR\PT4 intact and ship a complete second copy beside Net10.
Copy-Item -LiteralPath $pt4Source -Destination (Join-Path $kit 'PT4') -Recurse -Force
Copy-Item -LiteralPath $plugin -Destination $stage
$utf8 = New-Object Text.UTF8Encoding($true)
[IO.File]::WriteAllLines((Join-Path $stage 'LibraryPaths.ini'),
    @('SourceDirectory=LibSource', 'NavigationSourcesOnly=true'), $utf8)
[IO.File]::WriteAllText((Join-Path $stage 'CompileNet10Plugin.ini'),
    "# Installed paths are relative to the IDE executable directory.$([Environment]::NewLine)RuntimeDirectory=Net10$([Environment]::NewLine)DotnetPath=dotnet$([Environment]::NewLine)", $utf8)

function Quote-Nsis([string]$Value) {
    if ($Value.IndexOfAny([char[]]"`r`n") -ge 0) { throw 'Line breaks in an NSIS path are not supported.' }
    return $Value.Replace('$', '$$').Replace('"', '$\"')
}
function Write-PayloadInclude([string]$Root, [string]$Name, [string[]]$BeforeFiles, [IO.FileInfo[]]$RootFiles) {
    $include = New-Object 'Collections.Generic.List[string]'
    $include.Add('; Generated installer payload; do not edit.')
    foreach ($line in $BeforeFiles) { $include.Add($line) }
    # Log directories before their contents so uninstall can remove them in reverse order.
    $directories = @($Root) + @(Get-ChildItem -LiteralPath $Root -Recurse -Directory | Sort-Object { $_.FullName.Length } | ForEach-Object FullName)
    foreach ($directory in $directories) {
        $relative = $directory.Substring($stage.Length + 1)
        $include.Add('${AddDirectory} "$INSTDIR\' + (Quote-Nsis $relative) + '"')
    }
    $outPath = $null
    $files = @($RootFiles | Where-Object { $null -ne $_ }) +
        @(Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName)
    foreach ($file in $files) {
        if ($file.Name -in @('dotnet.exe', 'coreclr.dll', 'System.Private.CoreLib.dll', 'PABCRtl.dll') -or
            $file.Extension -eq '.pdb') { throw "Unexpected installer payload: $($file.Name)" }
        $relativeDirectory = $file.DirectoryName.Substring($stage.Length).TrimStart('\')
        if ($outPath -ne $relativeDirectory) {
            $target = if ($relativeDirectory) { '$INSTDIR\' + (Quote-Nsis $relativeDirectory) } else { '$INSTDIR' }
            $include.Add('SetOutPath "' + $target + '"')
            $outPath = $relativeDirectory
        }
        $include.Add('File "' + (Quote-Nsis $file.FullName) + '"')
        $include.Add('${AddFile} "' + (Quote-Nsis $file.Name) + '"')
    }
    [IO.File]::WriteAllLines((Join-Path $stage $Name), $include, $utf8)
}

$manifest = Get-Content -LiteralPath (Join-Path $repositoryRoot 'bin-net10\net10-runtime.manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$oldDirectories = @('Net10\LibSource')
$cleanup = @(foreach ($file in $manifest.files) {
    if (-not $file.path.StartsWith('Lib\') -or [IO.Path]::GetExtension($file.path) -notin $sourceExtensions) { continue }
    $relative = $file.path.Substring(4)
    $effectiveSource = Join-Path $sharedSources ("Targets\net10\" + $relative)
    if (-not (Test-Path -LiteralPath $effectiveSource -PathType Leaf)) {
        $effectiveSource = Join-Path $sharedSources $relative
    }
    if (-not (Test-Path -LiteralPath $effectiveSource -PathType Leaf) -or
        (Get-FileHash -LiteralPath $effectiveSource).Hash -ne $file.sha256) {
        throw "Shared source differs from the prepared .NET 10 runtime: $relative. Rebuild the runtime and standard units before packaging."
    }
    'Delete "$INSTDIR\Net10\Lib\' + (Quote-Nsis $relative) + '"'
    'Delete "$INSTDIR\Net10\LibSource\' + (Quote-Nsis $relative) + '"'
    $directory = Split-Path -Parent $relative
    while ($directory) {
        $oldDirectories += 'Net10\LibSource\' + $directory
        $directory = Split-Path -Parent $directory
    }
})
$cleanup += @(foreach ($directory in $oldDirectories | Sort-Object -Unique | Sort-Object Length -Descending) {
    'RMDir "$INSTDIR\' + (Quote-Nsis $directory) + '"'
})
Write-PayloadInclude $sharedSources 'shared-library-payload.nsh' $cleanup @((Get-Item -LiteralPath (Join-Path $stage 'LibraryPaths.ini')))
Write-PayloadInclude $kit 'net10-payload.nsh'
Write-Host "NET10_INSTALLER_PAYLOAD=$stage"
if ($StageOnly) { return }

if (-not $OutputFile) { $OutputFile = Join-Path $repositoryRoot 'Release\PascalABCNETSetupNet10.exe' }
$OutputFile = [IO.Path]::GetFullPath($OutputFile)
New-Item -ItemType Directory -Path (Split-Path -Parent $OutputFile) -Force | Out-Null
if (-not $NsisCompiler) { $NsisCompiler = Join-Path $repositoryRoot 'Utils\NSIS2\Bin\makensis.exe' }
Push-Location $generators
try {
    & $NsisCompiler '/V3' '/INPUTCHARSET' 'UTF8' "/DPABC_NET10_PAYLOAD_DIR=$stage" "/DPABC_INSTALLER_OUTFILE=$OutputFile" 'PascalABCNETNet10.nsi'
    if ($LASTEXITCODE -ne 0) { throw "NSIS compilation failed with exit code $LASTEXITCODE." }
}
finally { Pop-Location }
if (-not (Test-Path -LiteralPath $OutputFile -PathType Leaf)) { throw 'NSIS did not create the installer.' }
Write-Host "Created: $OutputFile ($((Get-Item -LiteralPath $OutputFile).Length) bytes)"

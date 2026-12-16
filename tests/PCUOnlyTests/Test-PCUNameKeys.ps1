[CmdletBinding()]
param([ValidateSet('net472', 'net10')][string]$Target = 'net472')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$compiler = if ($Target -eq 'net472') { Join-Path $root 'bin\pabcnetcclear.exe' } else { Join-Path $root 'bin-net10\pabcnetcclear.dll' }
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Missing $compiler" }

function Read-PcuNames([string]$file) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($file))
    try {
        if ((-join $reader.ReadChars(3)) -ne 'PCU') { throw "Invalid PCU: $file" }
        $version = $reader.ReadInt16()
        $expectedVersion = if ($Target -eq 'net472') { 126 } else { 127 }
        if ($version -ne $expectedVersion) { throw "Unexpected PCU version $version; rebuild the compiler and standard modules" }
        $null = $reader.ReadInt32() # Revision
        $null = $reader.ReadInt64() # CRC
        $null = $reader.ReadBoolean() # UseRtlDll
        if ($reader.ReadBoolean()) { $null = $reader.ReadString() } # SourceFileName
        $null = $reader.ReadString() # languageName
        foreach ($scope in @('interface', 'implementation')) {
            $count = $reader.ReadInt32()
            for ($i = 0; $i -lt $count; $i++) {
                $name = $reader.ReadString()
                $offset = $reader.ReadInt32()
                $null = $reader.ReadByte() # symbol_kind
                $null = $reader.ReadByte() # special_scope
                $null = $reader.ReadBoolean() # always_restore
                [pscustomobject]@{
                    Scope = $scope
                    Name = $name
                    Offset = $offset
                    Kind = $reader.ReadByte()
                    Hash = $reader.ReadUInt64()
                }
            }
        }
    }
    finally { $reader.Dispose() }
}

function Invoke-PcuCompiler([string[]]$compilerArguments) {
    $ErrorActionPreference = 'Continue'
    $output = if ($Target -eq 'net472') { & $compiler @compilerArguments 2>&1 } else { & dotnet $compiler @compilerArguments 2>&1 }
    if ($LASTEXITCODE -ne 0) { throw ($output -join [Environment]::NewLine) }
}

$source = @'
unit KeyFixture;

interface

const Marker = 3;
type TItem = class end;
var SharedValue: integer;
event Changed: procedure;

procedure Touch;
function Square(x: integer): integer; overload;
function Square(x: real): real; overload;
function Keep<T>(x: List<T>): List<T>;

implementation

var Hidden: integer;

procedure Touch := Inc(Hidden);
function Square(x: integer): integer := x * x;
function Square(x: real): real := x * x;
function Keep<T>(x: List<T>): List<T> := x;

end.
'@

$work = Join-Path ([IO.Path]::GetTempPath()) ('pabc-pcu-name-keys-' + [Guid]::NewGuid().ToString('N'))
foreach ($layout in @('before', 'after')) {
    $dir = Join-Path $work $layout
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $sourceText = $source
    if ($layout -eq 'after') {
        # Добавляем объявление, меняем порядок перегрузок и имена параметров.
        $sourceText = $sourceText.Replace('const Marker', ('const Added = 1;' + [Environment]::NewLine + 'const Marker'))
        $sourceText = $sourceText -replace '(function Square\(x: integer\): integer; overload;)(\r?\n)(function Square\(x: real\): real; overload;)', '$3$2$1'
        $sourceText = $sourceText.Replace('Keep<T>(x: List<T>): List<T>', 'Keep<U>(items: List<U>): List<U>').Replace('List<U> := x;', 'List<U> := items;')
        $sourceText = $sourceText.Replace('x * x;', 'x * x + 0;')
    }
    Set-Content -LiteralPath (Join-Path $dir 'KeyFixture.pas') -Value $sourceText -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $dir 'Probe.pas') -Value 'uses KeyFixture; begin assert(Square(Marker) = 9); Touch end.' -Encoding ASCII
    Push-Location $dir
    try {
        Invoke-PcuCompiler @('/pcuonly', 'Probe.pas', $dir)
        if ($layout -eq 'after') {
            # Читаем готовый PCU в другом процессе без исходника модуля.
            Move-Item -LiteralPath 'KeyFixture.pas' -Destination 'KeyFixture.pas.hidden'
            Invoke-PcuCompiler @('Probe.pas', $dir)
        }
    }
    finally { Pop-Location }
}

$before = @(Read-PcuNames (Join-Path $work 'before\KeyFixture.pcu'))
$after = @(Read-PcuNames (Join-Path $work 'after\KeyFixture.pcu'))
$expected = @{ Marker = 5; TItem = 1; SharedValue = 4; Changed = 6; Touch = 3; Square = 2; Keep = 2; Hidden = 4 }
$moved = $false
foreach ($name in $expected.Keys) {
    $scope = if ($name -eq 'Hidden') { 'implementation' } else { 'interface' }
    $old = @($before | Where-Object { $_.Scope -eq $scope -and $_.Name -eq $name })
    $new = @($after | Where-Object { $_.Scope -eq $scope -and $_.Name -eq $name })
    $count = if ($name -eq 'Square') { 2 } else { 1 }
    if ($old.Count -ne $count -or $new.Count -ne $count) { throw "Incorrect entries for $name; files: $work" }
    if (@(($old + $new) | Where-Object { $_.Kind -ne $expected[$name] -or $_.Hash -eq 0 }).Count) {
        throw "Incorrect kind or missing hash for $name"
    }
    if (@($old.Hash | Sort-Object -Unique).Count -ne $count) { throw "Overloads not distinguished: $name" }
    foreach ($entry in $old) {
        $current = @($new | Where-Object Hash -eq $entry.Hash)
        if ($current.Count -ne 1) { throw "Unstable hash for $name" }
        if ($current[0].Offset -ne $entry.Offset) { $moved = $true }
    }
}
if (-not $moved) { throw 'Fixture did not change any declaration offsets' }
Write-Host "PASS [$Target]: PCU name kinds, stable hashes, distinct overloads and reading saved PCU"

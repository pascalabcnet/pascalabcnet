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
        $expectedVersion = if ($Target -eq 'net472') { 147 } else { 148 }
        if ($version -ne $expectedVersion) { throw "Unexpected PCU version $version; rebuild the compiler and standard modules" }
        $null = $reader.ReadInt32() # Revision
        $null = $reader.ReadInt64() # CRC
        $null = $reader.ReadBoolean() # UseRtlDll
        $null = $reader.ReadBoolean() # IncludeDebugInfo
        $null = $reader.ReadString() # SourceFileName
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

# Готовый Calc.pcu должен пережить замену MathOps.pcu без исходника Calc.
$callerDir = Join-Path $work 'caller'
$replacementDir = Join-Path $work 'replacement'
$consumerDir = Join-Path $work 'consumer'
$incompatibleDir = Join-Path $work 'incompatible'
foreach ($directory in @($callerDir, $replacementDir, $consumerDir, $incompatibleDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$mathSource = @'
unit MathOps;

interface

const Marker = 1;

function Square(x: integer): integer; overload;
function Square(x: real): real; overload;
procedure Advance(var value: integer);
function Constrained<T>(value: T): integer; where T: class;
function InterfaceOrder<T>(value: T): integer; where T: System.IComparable, System.IConvertible;

implementation

function Square(x: integer): integer := x * x;
function Square(x: real): real := x * x;
procedure Advance(var value: integer) := Inc(value);
function Constrained<T>(value: T): integer; where T: class;
begin
  Result := 100;
end;

function InterfaceOrder<T>(value: T): integer; where T: System.IComparable, System.IConvertible;
begin
  Result := 0;
end;

function Square(Self: real): real; extensionmethod := -1;

end.
'@
$calcSource = @'
unit Calc;

interface

function Compute: integer;

implementation

uses MathOps;

function Compute: integer;
begin
  var value := Square(4);
  Advance(value);
  Result := value + Round(Square(2.5) * 4) + Constrained('text');
end;

end.
'@
Set-Content -LiteralPath (Join-Path $callerDir 'MathOps.pas') -Value $mathSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $callerDir 'Calc.pas') -Value $calcSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $callerDir 'BuildMath.pas') -Value 'uses MathOps; begin end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $callerDir 'BuildCalc.pas') -Value 'uses Calc; begin end.' -Encoding ASCII
Push-Location $callerDir
try {
    Invoke-PcuCompiler @('/pcuonly', 'BuildMath.pas', $callerDir)
    Move-Item -LiteralPath 'MathOps.pas' -Destination 'MathOps.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildCalc.pas', $callerDir)
}
finally { Pop-Location }

# Новая константа сдвигает записи в теле; изменённые результаты доказывают, что вызывается новый MathOps.
$replacement = $mathSource.Replace('const Marker', ('const Padding = 123456;' + [Environment]::NewLine + 'const Marker'))
$replacement = $replacement.Replace('integer := x * x;', 'integer := x * x + 10;').Replace('real := x * x;', 'real := x * x + 1;')
$replacement = $replacement.Replace('Inc(value);', 'Inc(value, 2);')
$replacement = $replacement.Replace('System.IComparable, System.IConvertible', 'System.IConvertible, System.IComparable')
Set-Content -LiteralPath (Join-Path $replacementDir 'MathOps.pas') -Value $replacement -Encoding ASCII
Copy-Item -LiteralPath (Join-Path $callerDir 'BuildMath.pas') -Destination $replacementDir
Push-Location $replacementDir
try { Invoke-PcuCompiler @('/pcuonly', 'BuildMath.pas', $replacementDir) }
finally { Pop-Location }

$oldMath = @(Read-PcuNames (Join-Path $callerDir 'MathOps.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Name -in @('Square', 'Advance') })
$newMath = @(Read-PcuNames (Join-Path $replacementDir 'MathOps.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Name -in @('Square', 'Advance') })
if ($oldMath.Count -ne 3 -or $newMath.Count -ne 3) { throw 'Expected two overloads and one procedure in MathOps' }
$extension = @(Read-PcuNames (Join-Path $replacementDir 'MathOps.pcu') |
    Where-Object { $_.Scope -eq 'implementation' -and $_.Name -eq 'Square' })
if ($extension.Count -ne 1 -or $newMath.Hash -contains $extension[0].Hash) {
    throw 'The free function and its same-signature extension must have distinct hashes'
}

foreach ($entry in $oldMath) {
    $match = @($newMath | Where-Object Hash -eq $entry.Hash)
    if ($match.Count -ne 1 -or $match[0].Offset -eq $entry.Offset) {
        throw "Expected a stable hash and a different offset for $($entry.Name); files: $work"
    }
}

function Get-InterfaceFunctionHash([string]$path, [string]$name) {
    $entry = @(Read-PcuNames $path | Where-Object { $_.Scope -eq 'interface' -and $_.Name -eq $name })
    if ($entry.Count -ne 1 -or $entry[0].Kind -ne 2) { throw "Expected one function $name in $path" }
    return $entry[0].Hash
}
$originalMathPath = Join-Path $callerDir 'MathOps.pcu'
$newMathPath = Join-Path $replacementDir 'MathOps.pcu'
if ((Get-InterfaceFunctionHash $originalMathPath 'InterfaceOrder') -ne (Get-InterfaceFunctionHash $newMathPath 'InterfaceOrder')) {
    throw 'Changing the order of interface constraints changed the hash'
}

Copy-Item -LiteralPath (Join-Path $callerDir 'Calc.pcu') -Destination $consumerDir
Copy-Item -LiteralPath (Join-Path $replacementDir 'MathOps.pcu') -Destination $consumerDir
Set-Content -LiteralPath (Join-Path $consumerDir 'CheckCalc.pas') -Value 'uses Calc; begin if Compute <> 157 then Halt(1); Println(''CALC_OK'') end.' -Encoding ASCII
Push-Location $consumerDir
try {
    $calcHash = (Get-FileHash -LiteralPath 'Calc.pcu').Hash
    Invoke-PcuCompiler @('CheckCalc.pas', $consumerDir)
    if ((Get-FileHash -LiteralPath 'Calc.pcu').Hash -ne $calcHash) { throw 'Calc.pcu was rewritten' }
    $output = if ($Target -eq 'net472') { & '.\CheckCalc.exe' } else { & dotnet '.\CheckCalc.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'CALC_OK') { throw "Old Calc.pcu failed to use new MathOps.pcu; files: $work" }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old Calc.pcu calls relocated declarations in new MathOps.pcu; constraint order is ignored"

# У старого Calc исходника нет, а прежний Constrained<string> больше не допустим.
$incompatibleSource = $replacement.Replace('where T: class;', 'where T: record;')
Set-Content -LiteralPath (Join-Path $incompatibleDir 'MathOps.pas') -Value $incompatibleSource -Encoding ASCII
Copy-Item -LiteralPath (Join-Path $callerDir 'BuildMath.pas') -Destination $incompatibleDir
Push-Location $incompatibleDir
try { Invoke-PcuCompiler @('/pcuonly', 'BuildMath.pas', $incompatibleDir) }
finally { Pop-Location }

$oldHash = Get-InterfaceFunctionHash $originalMathPath 'Constrained'
$incompatiblePcu = Join-Path $incompatibleDir 'MathOps.pcu'
if ($oldHash -eq (Get-InterfaceFunctionHash $incompatiblePcu 'Constrained')) {
    throw 'Changing where T: class to where T: record did not change the hash'
}
Copy-Item -LiteralPath $incompatiblePcu -Destination $consumerDir -Force
Set-Content -LiteralPath (Join-Path $consumerDir 'RejectCalc.pas') -Value 'uses Calc; begin Println(Compute) end.' -Encoding ASCII
Push-Location $consumerDir
try {
    $rejected = $false
    try { Invoke-PcuCompiler @('RejectCalc.pas', $consumerDir) }
    catch {
        if ($_.Exception.Message -notmatch 'Invalid unit Calc') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Old Calc.pcu was accepted after changing the generic constraint' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old Calc.pcu is rejected after changing where T: class to where T: record"


# MathOps заменяется новым PCU, а посредник и Calc остаются в старом виде.
$reexportDir = Join-Path $work 'reexport'
New-Item -ItemType Directory -Path $reexportDir -Force | Out-Null
Copy-Item -LiteralPath $originalMathPath -Destination $reexportDir
$relaySource = @'
unit MathRelay;

interface

uses MathOps;

export MathOps.Square as Sqr;

implementation

end.
'@
$aliasCalcSource = @'
unit Calc;

interface

function CheckReexport: boolean;

implementation

uses MathRelay;

function CheckReexport: boolean := (Sqr(4) = 26) and (Sqr(2.5) = 7.25);

end.
'@
Set-Content -LiteralPath (Join-Path $reexportDir 'MathRelay.pas') -Value $relaySource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $reexportDir 'Calc.pas') -Value $aliasCalcSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $reexportDir 'BuildRelay.pas') -Value 'uses MathRelay; begin end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $reexportDir 'BuildCalc.pas') -Value 'uses Calc; begin end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $reexportDir 'CheckAlias.pas') -Value 'uses Calc; begin if not CheckReexport then Halt(1); Println(''REEXPORT_OK'') end.' -Encoding ASCII
Push-Location $reexportDir
try {
    Invoke-PcuCompiler @('/pcuonly', 'BuildRelay.pas', $reexportDir)
    Move-Item -LiteralPath 'MathRelay.pas' -Destination 'MathRelay.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildCalc.pas', $reexportDir)
    Move-Item -LiteralPath 'Calc.pas' -Destination 'Calc.pas.hidden'

    $relayHash = (Get-FileHash -LiteralPath 'MathRelay.pcu').Hash
    $calcHash = (Get-FileHash -LiteralPath 'Calc.pcu').Hash
    Copy-Item -LiteralPath $newMathPath -Destination (Join-Path $reexportDir 'MathOps.pcu') -Force

    Invoke-PcuCompiler @('CheckAlias.pas', $reexportDir)
    $output = if ($Target -eq 'net472') { & '.\CheckAlias.exe' } else { & dotnet '.\CheckAlias.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'REEXPORT_OK') {
        throw "Old PCUs failed to call relocated overloads through reexport; files: $work"
    }
    if ((Get-FileHash -LiteralPath 'MathRelay.pcu').Hash -ne $relayHash -or
        (Get-FileHash -LiteralPath 'Calc.pcu').Hash -ne $calcHash) {
        throw 'A dependent PCU was rewritten'
    }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old MathRelay.pcu and Calc.pcu work with relocated overloads through reexport as"

# Глобальная переменная с тем же ключом должна читаться и записываться по новому смещению.
$globalsBeforeDir = Join-Path $work 'globals-before'
$globalsAfterDir = Join-Path $work 'globals-after'
$globalsConsumerDir = Join-Path $work 'globals-consumer'
$globalsIncompatibleDir = Join-Path $work 'globals-incompatible'
foreach ($directory in @($globalsBeforeDir, $globalsAfterDir, $globalsConsumerDir, $globalsIncompatibleDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$globalsSource = @'
unit Globals;

interface

var SharedValue: integer := 7;

implementation

end.
'@
$varCalcSource = @'
unit VarCalc;

interface

function AddAndRead: integer;

implementation

uses Globals;

function AddAndRead: integer;
begin
  SharedValue := SharedValue + 2;
  Result := SharedValue;
end;

end.
'@
Set-Content -LiteralPath (Join-Path $globalsBeforeDir 'Globals.pas') -Value $globalsSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $globalsBeforeDir 'BuildGlobals.pas') -Value 'uses Globals; begin end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $globalsBeforeDir 'VarCalc.pas') -Value $varCalcSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $globalsBeforeDir 'BuildVarCalc.pas') -Value 'uses VarCalc; begin end.' -Encoding ASCII
Push-Location $globalsBeforeDir
try {
    Invoke-PcuCompiler @('/pcuonly', 'BuildGlobals.pas', $globalsBeforeDir)
    Move-Item -LiteralPath 'Globals.pas' -Destination 'Globals.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildVarCalc.pas', $globalsBeforeDir)
}
finally { Pop-Location }

$shiftedGlobals = $globalsSource.Replace('var SharedValue: integer := 7;', ('var Padding: integer := 123;' + [Environment]::NewLine + 'var SharedValue: integer := 40;'))
foreach ($directory in @($globalsAfterDir, $globalsIncompatibleDir)) {
    $text = if ($directory -eq $globalsAfterDir) { $shiftedGlobals } else { $shiftedGlobals.Replace('SharedValue: integer', 'SharedValue: int64') }
    Set-Content -LiteralPath (Join-Path $directory 'Globals.pas') -Value $text -Encoding ASCII
    Copy-Item -LiteralPath (Join-Path $globalsBeforeDir 'BuildGlobals.pas') -Destination $directory
    Push-Location $directory
    try { Invoke-PcuCompiler @('/pcuonly', 'BuildGlobals.pas', $directory) }
    finally { Pop-Location }
}

function Get-SharedValueEntry([string]$directory) {
    $entries = @(Read-PcuNames (Join-Path $directory 'Globals.pcu') |
        Where-Object { $_.Scope -eq 'interface' -and $_.Name -eq 'SharedValue' -and $_.Kind -eq 4 })
    if ($entries.Count -ne 1) { throw "Expected one SharedValue in $directory" }
    return $entries[0]
}
$oldVariable = Get-SharedValueEntry $globalsBeforeDir
$newVariable = Get-SharedValueEntry $globalsAfterDir
if ($oldVariable.Hash -ne $newVariable.Hash -or $oldVariable.Offset -eq $newVariable.Offset) {
    throw 'Expected a stable hash and a different offset for SharedValue'
}
$incompatibleVariable = Get-SharedValueEntry $globalsIncompatibleDir
if ($oldVariable.Hash -eq $incompatibleVariable.Hash) {
    throw 'Changing the type of SharedValue did not change its hash'
}

Copy-Item -LiteralPath (Join-Path $globalsBeforeDir 'VarCalc.pcu') -Destination $globalsConsumerDir
Copy-Item -LiteralPath (Join-Path $globalsAfterDir 'Globals.pcu') -Destination $globalsConsumerDir
Set-Content -LiteralPath (Join-Path $globalsConsumerDir 'CheckGlobals.pas') -Value 'uses VarCalc; begin if AddAndRead <> 42 then Halt(1); if AddAndRead <> 44 then Halt(2); Println(''GLOBALS_OK'') end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $globalsConsumerDir 'RejectGlobals.pas') -Value 'uses VarCalc; begin Println(AddAndRead) end.' -Encoding ASCII
Push-Location $globalsConsumerDir
try {
    $varCalcHash = (Get-FileHash -LiteralPath 'VarCalc.pcu').Hash
    Invoke-PcuCompiler @('CheckGlobals.pas', $globalsConsumerDir)
    $output = if ($Target -eq 'net472') { & '.\CheckGlobals.exe' } else { & dotnet '.\CheckGlobals.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'GLOBALS_OK') {
        throw "Old VarCalc.pcu failed to use relocated SharedValue; files: $work"
    }
    if ((Get-FileHash -LiteralPath 'VarCalc.pcu').Hash -ne $varCalcHash) { throw 'VarCalc.pcu was rewritten' }

    Copy-Item -LiteralPath (Join-Path $globalsIncompatibleDir 'Globals.pcu') -Destination $globalsConsumerDir -Force
    $rejected = $false
    try { Invoke-PcuCompiler @('RejectGlobals.pas', $globalsConsumerDir) }
    catch {
        if ($_.Exception.Message -notmatch 'Invalid unit VarCalc') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Old VarCalc.pcu was accepted after changing the variable type' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old VarCalc.pcu reads and writes relocated SharedValue and rejects a changed type"

# Две одинаковые сборки по смыслу: отличаются только позиции двух массивов.
$constBeforeDir = Join-Path $work 'constants-before'
$constAfterDir = Join-Path $work 'constants-after'
$constConsumerDir = Join-Path $work 'constants-consumer'
foreach ($directory in @($constBeforeDir, $constAfterDir, $constConsumerDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$constSource = @'
unit ValuesUnit;

interface

const
  Limit = 7;
  Data: array of integer = (20, 30);
  Decoy: array of integer = (100, 200);

implementation

end.
'@
$constCalcSource = @'
unit ConstCalc;

interface

function ReadValue: integer;

implementation

uses ValuesUnit;

function ReadValue: integer := ValuesUnit.Data[0] + ValuesUnit.Limit;

end.
'@
foreach ($directory in @($constBeforeDir, $constAfterDir)) {
    $text = $constSource
    if ($directory -eq $constAfterDir) {
        $text = $text -replace '(  Data: array of integer = \(20, 30\);)(\r?\n)(  Decoy: array of integer = \(100, 200\);)', '$3$2$1'
        if ($text -eq $constSource) { throw 'Fixture did not reorder constants' }
    }

    Set-Content -LiteralPath (Join-Path $directory 'ValuesUnit.pas') -Value $text -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $directory 'BuildValues.pas') -Value 'uses ValuesUnit; begin end.' -Encoding ASCII
    Push-Location $directory
    try { Invoke-PcuCompiler @('/pcuonly', 'BuildValues.pas', $directory) }
    finally { Pop-Location }
}

Set-Content -LiteralPath (Join-Path $constBeforeDir 'ConstCalc.pas') -Value $constCalcSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $constBeforeDir 'BuildConstCalc.pas') -Value 'uses ConstCalc; begin end.' -Encoding ASCII
Move-Item -LiteralPath (Join-Path $constBeforeDir 'ValuesUnit.pas') -Destination (Join-Path $constBeforeDir 'ValuesUnit.pas.hidden')
Push-Location $constBeforeDir
try { Invoke-PcuCompiler @('/pcuonly', 'BuildConstCalc.pas', $constBeforeDir) }
finally { Pop-Location }

$oldConstants = @(Read-PcuNames (Join-Path $constBeforeDir 'ValuesUnit.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 5 })
$newConstants = @(Read-PcuNames (Join-Path $constAfterDir 'ValuesUnit.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 5 })
$beforeData = @($oldConstants | Where-Object Name -eq 'Data')
$afterData = @($newConstants | Where-Object Name -eq 'Data')
$afterDecoy = @($newConstants | Where-Object Name -eq 'Decoy')
if ($beforeData.Count -ne 1 -or $afterData.Count -ne 1 -or $afterDecoy.Count -ne 1) {
    throw 'Expected both array constants in ValuesUnit.pcu'
}
if ($beforeData[0].Hash -ne $afterData[0].Hash -or $beforeData[0].Offset -eq $afterData[0].Offset -or
    $beforeData[0].Offset -ne $afterDecoy[0].Offset) {
    throw 'Expected a stable hash for Data and its old offset to point to Decoy'
}

Copy-Item -LiteralPath (Join-Path $constBeforeDir 'ConstCalc.pcu') -Destination $constConsumerDir
Copy-Item -LiteralPath (Join-Path $constAfterDir 'ValuesUnit.pcu') -Destination $constConsumerDir
Set-Content -LiteralPath (Join-Path $constConsumerDir 'CheckConstants.pas') -Value 'uses ConstCalc; begin if ReadValue <> 27 then Halt(1); Println(''CONSTANTS_OK'') end.' -Encoding ASCII
Push-Location $constConsumerDir
try {
    $constCalcHash = (Get-FileHash -LiteralPath 'ConstCalc.pcu').Hash
    Invoke-PcuCompiler @('CheckConstants.pas', $constConsumerDir)
    $output = if ($Target -eq 'net472') { & '.\CheckConstants.exe' } else { & dotnet '.\CheckConstants.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'CONSTANTS_OK') {
        throw "Old ConstCalc.pcu failed to use relocated Data; files: $work"
    }
    if ((Get-FileHash -LiteralPath 'ConstCalc.pcu').Hash -ne $constCalcHash) { throw 'ConstCalc.pcu was rewritten' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old ConstCalc.pcu reads the relocated array constant"

# Меняем порядок объявлений, не меняя сами типы или синоним.
$typeBeforeDir = Join-Path $work 'types-before'
$typeAfterDir = Join-Path $work 'types-after'
$typeConsumerDir = Join-Path $work 'types-consumer'
foreach ($directory in @($typeBeforeDir, $typeAfterDir, $typeConsumerDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$typeSource = @'
unit TypesOrigin;

interface

type
  A = class end;
  B = class end;
  TBox<T> = class end;
  TAlt<T> = class end;

implementation

end.
'@
$typeAliasSource = @'
unit TypeAliases;

interface

uses TypesOrigin;

type AliasA = TypesOrigin.A;

implementation

end.
'@
$typeCalcSource = @'
unit TypeCalc;

interface

function DirectType: System.Type;
function AliasedType: System.Type;
function GenericBoxType: System.Type;

implementation

uses TypesOrigin, TypeAliases;

function DirectType: System.Type := typeof(TypesOrigin.A);
function AliasedType: System.Type := typeof(TypeAliases.AliasA);
function GenericBoxType: System.Type := typeof(TBox<integer>);

end.
'@
foreach ($directory in @($typeBeforeDir, $typeAfterDir)) {
    $text = $typeSource
    if ($directory -eq $typeAfterDir) {
        $text = $text -replace '(  A = class end;)(\r?\n)(  B = class end;)', '$3$2$1'
        if ($text -eq $typeSource) { throw 'Fixture did not reorder types' }
        $text = $text -replace '(  TBox<T> = class end;)(\r?\n)(  TAlt<T> = class end;)', '$3$2$1'
    }

    Set-Content -LiteralPath (Join-Path $directory 'TypesOrigin.pas') -Value $text -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $directory 'BuildTypes.pas') -Value 'uses TypesOrigin; begin end.' -Encoding ASCII
    Push-Location $directory
    try { Invoke-PcuCompiler @('/pcuonly', 'BuildTypes.pas', $directory) }
    finally { Pop-Location }
}

Set-Content -LiteralPath (Join-Path $typeBeforeDir 'TypeAliases.pas') -Value $typeAliasSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $typeBeforeDir 'TypeCalc.pas') -Value $typeCalcSource -Encoding ASCII
Set-Content -LiteralPath (Join-Path $typeBeforeDir 'BuildAliases.pas') -Value 'uses TypeAliases; begin end.' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $typeBeforeDir 'BuildTypeCalc.pas') -Value 'uses TypeCalc; begin end.' -Encoding ASCII
Push-Location $typeBeforeDir
try {
    Move-Item -LiteralPath 'TypesOrigin.pas' -Destination 'TypesOrigin.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildAliases.pas', $typeBeforeDir)
    Move-Item -LiteralPath 'TypeAliases.pas' -Destination 'TypeAliases.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildTypeCalc.pas', $typeBeforeDir)
}
finally { Pop-Location }

$beforeType = @(Read-PcuNames (Join-Path $typeBeforeDir 'TypesOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 -and $_.Name -eq 'A' })
$afterType = @(Read-PcuNames (Join-Path $typeAfterDir 'TypesOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 -and $_.Name -eq 'A' })
if ($beforeType.Count -ne 1 -or $afterType.Count -ne 1 -or
    $beforeType[0].Hash -ne $afterType[0].Hash -or $beforeType[0].Offset -eq $afterType[0].Offset) {
    throw 'Expected a stable hash and a different offset for type A'
}

# Старое смещение открытого generic-класса должно теперь указывать на другой класс той же арности.
$oldBox = @(Read-PcuNames (Join-Path $typeBeforeDir 'TypesOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 -and $_.Name -eq 'TBox`1' })
$newTypes = @(Read-PcuNames (Join-Path $typeAfterDir 'TypesOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 })
$newBox = @($newTypes | Where-Object Name -eq 'TBox`1')
$newAlt = @($newTypes | Where-Object Name -eq 'TAlt`1')
if ($oldBox.Count -ne 1 -or $newBox.Count -ne 1 -or $newAlt.Count -ne 1) {
    throw "Missing generic classes in TypesOrigin.pcu; files: $work"
}
if ($oldBox[0].Hash -ne $newBox[0].Hash -or $newBox[0].Hash -eq $newAlt[0].Hash -or
    $oldBox[0].Offset -eq $newBox[0].Offset -or $oldBox[0].Offset -ne $newAlt[0].Offset) {
    throw "Expected a stable hash for TBox<T> and TAlt<T> at its old offset; files: $work"
}

foreach ($file in @('TypeAliases.pcu', 'TypeCalc.pcu')) {
    Copy-Item -LiteralPath (Join-Path $typeBeforeDir $file) -Destination $typeConsumerDir
}
Copy-Item -LiteralPath (Join-Path $typeAfterDir 'TypesOrigin.pcu') -Destination $typeConsumerDir
$checkTypes = @'
uses TypeCalc, TypeAliases, TypesOrigin;

begin
  if DirectType <> typeof(TypesOrigin.A) then Halt(1);
  if AliasedType <> DirectType then Halt(2);
  if typeof(AliasA) <> DirectType then Halt(3);
  Println('TYPES_OK');
  if GenericBoxType <> typeof(TBox<integer>) then Halt(4);
  Println('GENERIC_TYPES_OK');
end.
'@
Set-Content -LiteralPath (Join-Path $typeConsumerDir 'CheckTypes.pas') -Value $checkTypes -Encoding ASCII
Push-Location $typeConsumerDir
try {
    $calcHash = (Get-FileHash -LiteralPath 'TypeCalc.pcu').Hash
    $aliasHash = (Get-FileHash -LiteralPath 'TypeAliases.pcu').Hash
    Invoke-PcuCompiler @('CheckTypes.pas', $typeConsumerDir)
    $output = if ($Target -eq 'net472') { & '.\CheckTypes.exe' } else { & dotnet '.\CheckTypes.exe' }
    if ($output -notcontains 'TYPES_OK') {
        throw "Old PCUs failed to resolve relocated type A and its synonym; files: $work"
    }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'GENERIC_TYPES_OK') {
        throw "Old TypeCalc.pcu failed to resolve relocated TBox<T> (exit $LASTEXITCODE); files: $work"
    }
    if ((Get-FileHash -LiteralPath 'TypeCalc.pcu').Hash -ne $calcHash -or
        (Get-FileHash -LiteralPath 'TypeAliases.pcu').Hash -ne $aliasHash) {
        throw 'A dependent PCU was rewritten'
    }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old PCUs find relocated type A directly and through a type synonym"
Write-Host "PASS [$Target]: old PCU finds relocated generic class TBox<T>"

# Сдвигаем класс, обычные методы, конструктор и generic-метод. Порядок ограничений несущественен.
$methodsBeforeDir = Join-Path $work 'methods-before'
$methodsAfterDir = Join-Path $work 'methods-after'
$methodsChangedDir = Join-Path $work 'methods-changed'
$methodsConsumerDir = Join-Path $work 'methods-consumer'
$methodsSource = @'
unit MethodOrigin;

interface

type
  TNumbers = class
    public
    Stored: integer;
    static function StaticValue(x: integer): integer := x + 10;
    static function StaticValue(x: real): integer := 1000;
    function InstanceValue(x: integer): integer := x + 20;
    function InstanceValue(x: real): integer := 2000;
    constructor Create(x: integer); begin Stored := x + 30 end;
    constructor Create(x: real); begin Stored := 3000 end;
    function GenericValue<T>(x: T): integer; where T: System.IComparable, System.IConvertible; begin Result := 40 end;
    function GenericOther<T>(x: T): integer; where T: System.IComparable; begin Result := 4000 end;
  end;
  TPadding = class end;

implementation

end.
'@

foreach ($directory in @($methodsBeforeDir, $methodsAfterDir, $methodsChangedDir, $methodsConsumerDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
foreach ($directory in @($methodsBeforeDir, $methodsAfterDir, $methodsChangedDir)) {
    $text = $methodsSource
    if ($directory -ne $methodsBeforeDir) {
        $text = $text -replace '(?m)^  TPadding = class end;\r?\n', ''
        $text = $text -replace '(  TNumbers = class)', ('  TPadding = class end;' + [Environment]::NewLine + '$1')
        $text = $text -replace '(    static function StaticValue\(x: integer\).*;)(\r?\n)(    static function StaticValue\(x: real\).*;)', '$3$2$1'
        $text = $text -replace '(    function InstanceValue\(x: integer\).*;)(\r?\n)(    function InstanceValue\(x: real\).*;)', '$3$2$1'
        $text = $text -replace '(    constructor Create\(x: integer\).*;)(\r?\n)(    constructor Create\(x: real\).*;)', '$3$2$1'
        $text = $text -replace '(    function GenericValue<T>.*;)(\r?\n)(    function GenericOther<T>.*;)', '$3$2$1'
        if ($directory -eq $methodsChangedDir) {
            # string остаётся допустимым аргументом. Отклонить старую ссылку должен именно хеш.
            $text = $text.Replace('System.IComparable, System.IConvertible', 'System.IComparable')
        }
        else {
            $text = $text.Replace('System.IComparable, System.IConvertible', 'System.IConvertible, System.IComparable')
        }
    }
    Set-Content -LiteralPath (Join-Path $directory 'MethodOrigin.pas') -Value $text -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $directory 'BuildMethods.pas') -Value 'uses MethodOrigin; begin end.' -Encoding ASCII
    Push-Location $directory
    try { Invoke-PcuCompiler @('/pcuonly', 'BuildMethods.pas', $directory) }
    finally { Pop-Location }
}

$beforeClass = @(Read-PcuNames (Join-Path $methodsBeforeDir 'MethodOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 -and $_.Name -eq 'TNumbers' })
$afterClass = @(Read-PcuNames (Join-Path $methodsAfterDir 'MethodOrigin.pcu') | Where-Object { $_.Scope -eq 'interface' -and $_.Kind -eq 1 -and $_.Name -eq 'TNumbers' })
if ($beforeClass.Count -ne 1 -or $afterClass.Count -ne 1 -or
    $beforeClass[0].Hash -ne $afterClass[0].Hash -or $beforeClass[0].Offset -eq $afterClass[0].Offset) {
    throw "Expected a stable hash and a different offset for TNumbers; files: $work"
}

Set-Content -LiteralPath (Join-Path $methodsBeforeDir 'MethodCalc.pas') -Encoding ASCII -Value @'
unit MethodCalc;

interface

uses MethodOrigin;

function CallStatic(x: integer): integer;
function CallInstance(a: TNumbers; x: integer): integer;
function CallConstructor(x: integer): TNumbers;
function CallGeneric(a: TNumbers; x: string): integer;

implementation

function CallStatic(x: integer): integer := TNumbers.StaticValue(x);
function CallInstance(a: TNumbers; x: integer): integer := a.InstanceValue(x);
function CallConstructor(x: integer): TNumbers := new TNumbers(x);
function CallGeneric(a: TNumbers; x: string): integer := a.GenericValue(x);

end.
'@
Set-Content -LiteralPath (Join-Path $methodsBeforeDir 'BuildMethodCalc.pas') -Value 'uses MethodCalc; begin end.' -Encoding ASCII
Push-Location $methodsBeforeDir
try {
    Move-Item -LiteralPath 'MethodOrigin.pas' -Destination 'MethodOrigin.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildMethodCalc.pas', $methodsBeforeDir)
}
finally { Pop-Location }

Copy-Item -LiteralPath (Join-Path $methodsBeforeDir 'MethodCalc.pcu') -Destination $methodsConsumerDir
Copy-Item -LiteralPath (Join-Path $methodsAfterDir 'MethodOrigin.pcu') -Destination $methodsConsumerDir
Set-Content -LiteralPath (Join-Path $methodsConsumerDir 'CheckMethods.pas') -Encoding ASCII -Value @'
uses MethodCalc, MethodOrigin;

begin
  var a := CallConstructor(7);
  if CallStatic(7) <> 17 then Halt(1);
  if CallInstance(a, 7) <> 27 then Halt(2);
  if a.Stored <> 37 then Halt(3);
  if CallGeneric(a, 'abc') <> 40 then Halt(4);
  Println('METHODS_OK');
end.
'@
Push-Location $methodsConsumerDir
try {
    $calcHash = (Get-FileHash -LiteralPath 'MethodCalc.pcu').Hash
    Invoke-PcuCompiler @('CheckMethods.pas', $methodsConsumerDir)
    $output = if ($Target -eq 'net472') { & '.\CheckMethods.exe' } else { & dotnet '.\CheckMethods.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'METHODS_OK') {
        throw "Old MethodCalc.pcu failed to resolve relocated methods (exit $LASTEXITCODE); files: $work"
    }
    if ((Get-FileHash -LiteralPath 'MethodCalc.pcu').Hash -ne $calcHash) { throw 'MethodCalc.pcu was rewritten' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old PCU calls relocated methods, constructor and generic method; constraint order is ignored"

Copy-Item -LiteralPath (Join-Path $methodsChangedDir 'MethodOrigin.pcu') -Destination $methodsConsumerDir -Force
Set-Content -LiteralPath (Join-Path $methodsConsumerDir 'CheckNewConstraint.pas') -Encoding ASCII -Value @'
uses MethodOrigin;
begin
  var a := new TNumbers(7);
  Println(a.GenericValue('abc'));
end.
'@
Push-Location $methodsConsumerDir
try {
    Invoke-PcuCompiler @('CheckNewConstraint.pas', $methodsConsumerDir)
    $rejected = $false
    try { Invoke-PcuCompiler @('CheckMethods.pas', $methodsConsumerDir) }
    catch {
        if ($_.Exception.Message -notmatch 'Invalid unit MethodCalc') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Old MethodCalc.pcu was accepted after changing the generic method constraint' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old PCU is rejected after changing a generic method constraint"

# Перед целевыми членами добавляем однотипные объявления; старый клиент не пересобираем.
$membersBeforeDir = Join-Path $work 'members-before'
$membersAfterDir = Join-Path $work 'members-after'
$membersConsumerDir = Join-Path $work 'members-consumer'
foreach ($directory in @($membersBeforeDir, $membersAfterDir, $membersConsumerDir)) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}
$membersSource = @'
unit MemberOrigin;

interface

type TState = class
  private
    backing: integer;
  public
    Amount: integer;
    event Changed: System.Action;
    procedure Fire;
    begin
      if Changed <> nil then Changed();
    end;
    property Published: integer read backing write backing;
end;

implementation
end.
'@

foreach ($directory in @($membersBeforeDir, $membersAfterDir)) {
    $text = $membersSource
    if ($directory -eq $membersAfterDir) {
        $text = $text.Replace('    Amount: integer;', "    DecoyAmount: integer;`n    Amount: integer;")
        $text = $text.Replace('    property Published:', "    property DecoyProperty: integer read DecoyAmount write DecoyAmount;`n    property Published:")
        $text = $text.Replace('    event Changed:', "    event DecoyEvent: System.Action;`n    event Changed:")
    }
    Set-Content -LiteralPath (Join-Path $directory 'MemberOrigin.pas') -Value $text -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $directory 'BuildMembers.pas') -Value 'uses MemberOrigin; begin end.' -Encoding ASCII
    Push-Location $directory
    try { Invoke-PcuCompiler @('/pcuonly', 'BuildMembers.pas', $directory) }
    finally { Pop-Location }
}

Set-Content -LiteralPath (Join-Path $membersBeforeDir 'MemberCalc.pas') -Encoding ASCII -Value @'
unit MemberCalc;

interface
uses MemberOrigin;
procedure UseMembers(a: TState);

implementation
var Hits: integer;

procedure OnChanged := Inc(Hits);

procedure UseMembers(a: TState);
begin
  a.Amount := 12;
  a.Published := a.Amount + 3;
  a.Changed += OnChanged;
  a.Fire;
  if a.Amount <> 12 then Halt(1);
  if a.Published <> 15 then Halt(2);
  if Hits <> 1 then Halt(3);
end;

end.
'@
Set-Content -LiteralPath (Join-Path $membersBeforeDir 'BuildMemberCalc.pas') -Value 'uses MemberCalc; begin end.' -Encoding ASCII
Push-Location $membersBeforeDir
try {
    Move-Item -LiteralPath 'MemberOrigin.pas' -Destination 'MemberOrigin.pas.hidden'
    Invoke-PcuCompiler @('/pcuonly', 'BuildMemberCalc.pas', $membersBeforeDir)
}
finally { Pop-Location }

Copy-Item -LiteralPath (Join-Path $membersBeforeDir 'MemberCalc.pcu') -Destination $membersConsumerDir
Copy-Item -LiteralPath (Join-Path $membersAfterDir 'MemberOrigin.pcu') -Destination $membersConsumerDir
Set-Content -LiteralPath (Join-Path $membersConsumerDir 'CheckMembers.pas') -Encoding ASCII -Value @'
uses MemberCalc, MemberOrigin;
begin
  var a := new TState;
  UseMembers(a);
  if (a.Amount <> 12) or (a.Published <> 15) or (a.DecoyAmount <> 0) then Halt(4);
  Println('MEMBERS_OK');
end.
'@
Push-Location $membersConsumerDir
try {
    $calcHash = (Get-FileHash -LiteralPath 'MemberCalc.pcu').Hash
    Invoke-PcuCompiler @('CheckMembers.pas', $membersConsumerDir)
    $output = if ($Target -eq 'net472') { & '.\CheckMembers.exe' } else { & dotnet '.\CheckMembers.exe' }
    if ($LASTEXITCODE -ne 0 -or $output -notcontains 'MEMBERS_OK') {
        throw "Old MemberCalc.pcu failed to use relocated class members (exit $LASTEXITCODE); files: $work"
    }
    if ((Get-FileHash -LiteralPath 'MemberCalc.pcu').Hash -ne $calcHash) { throw 'MemberCalc.pcu was rewritten' }
}
finally { Pop-Location }
Write-Host "PASS [$Target]: old PCU reads and writes relocated field and property, subscribes and receives the event"

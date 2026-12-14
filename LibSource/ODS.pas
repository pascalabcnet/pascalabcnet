/// Чтение табличных данных из электронных таблиц формата ODS (OpenDocument Spreadsheet).
unit ODS;

// =============================================================
// Семантика модуля ODS
//
// - Нумерация листов, строк и столбцов начинается с нуля.
// - Таблицы представлены ступенчатыми массивами, все строки которых имеют одинаковую длину.
// - Границы таблицы определяются минимальным прямоугольником
//     от ячейки A1, содержащим все непустые ячейки.
// - Пустые ячейки представлены пустыми строками.
// - Пустые листы представлены пустыми массивами.
// - Внутренние пустые строки и столбцы сохраняются.
// - Конечные пустые строки и столбцы отбрасываются.
// - Для объединённых ячеек значение сохраняется только в верхней левой ячейке.
// - Формулы не вычисляются: читаются сохранённые результаты.
// - Преобразование чисел не зависит от региональных настроек системы (используется InvariantCulture).
// - При ошибке преобразования числового значения генерируется исключение с указанием координат ячейки.
// - При обращении к несуществующему листу генерируется исключение.
// - При чтении повреждённого файла генерируется исключение.
// - Форматирование и стили ячеек игнорируются.
// =============================================================

interface

/// Читает лист ODS-файла по номеру и возвращает таблицу строковых значений.
/// Нумерация листов начинается с нуля. По умолчанию читается первый лист.
/// Пустые ячейки представлены пустыми строками.
function ReadODS(fileName: string; sheetNum: integer := 0): array of array of string;

/// Читает лист ODS-файла по имени и возвращает таблицу строковых значений.
/// При отсутствии листа с указанным именем генерируется исключение.
function ReadODS(fileName, sheetName: string): array of array of string;

/// Читает лист ODS-файла и возвращает таблицу целых чисел.
/// По умолчанию читается первый лист.
/// Если значение ячейки не является допустимым целым числом, генерируется исключение.
function ReadODSAsIntegers(fileName: string; sheetNum: integer := 0): array of array of integer;

/// Читает лист ODS-файла и возвращает таблицу вещественных чисел.
/// По умолчанию читается первый лист.
/// Если значение ячейки не может быть преобразовано в конечное вещественное число, генерируется исключение.
function ReadODSAsReals(fileName: string; sheetNum: integer := 0): array of array of real;

/// Читает все листы ODS-файла и возвращает словарь, ключами которого являются имена листов, а значениями — таблицы строковых значений.
function ReadODSSheets(fileName: string): Dictionary<string, array of array of string>;

/// Возвращает массив имён всех листов ODS-файла в порядке их следования в документе.
function GetODSSheetNames(fileName: string): array of string;

implementation

{$reference System.IO.Compression.dll}
{$reference System.IO.Compression.FileSystem.dll}
{$reference System.Xml.dll}

uses System.IO, System.IO.Compression, System.Xml, System.Text,
  System.Globalization, System.Text.RegularExpressions;
  
uses System;  

const
  OfficeNS = 'urn:oasis:names:tc:opendocument:xmlns:office:1.0';
  TableNS = 'urn:oasis:names:tc:opendocument:xmlns:table:1.0';
  TextNS = 'urn:oasis:names:tc:opendocument:xmlns:text:1.0';
  MaxXmlSize = 64 * 1024 * 1024;
  MaxRows = 1048576;
  MaxColumns = 16384;
  MaxCells = 10000000;
  MaxCellText = 1000000;
  MaxText = 32000000;
  MaxDepth = 128;

type
  CellRun = class
    FirstCol, LastCol: integer;
    Value: string;
  end;
  RowRun = class
    FirstRow, LastRow: integer;
    Cells: List<CellRun>;
  end;
  
/// Выводит массив массивов в виде таблицы с автоматическим выравниванием столбцов.
/// Числовые столбцы выравниваются вправо, текстовые — влево.
/// decimals задаёт количество дробных знаков (-1 — обычный формат).
/// separator задаёт разделитель столбцов.
/// header выделяет первую строку таблицы как заголовок.
procedure PrintTable<T>(Self: array of array of T;
  decimals: integer := 2;
  separator: string := '  ';
  header: boolean := false); extensionmethod;
begin
  if (decimals < -1) or (decimals > 99) then
    raise new ArgumentOutOfRangeException('decimals');

  if Self = nil then
    exit;
  if Self.Length = 0 then
    exit;

  var fmt := $'G';
  if decimals >= 0 then
    fmt := 'F' + decimals.ToString;

  // Определяем количество столбцов
  var n := 0;
  foreach var row in Self do
    if row <> nil then
      n := Max(n, row.Length);

  var widths := new integer[n];
  var hasNumber := new boolean[n];
  var hasText := new boolean[n];

  var texts: array of array of string := nil;
  SetLength(texts, Self.Length);

  // Первую строку обычно исключаем из анализа
  var first := 1;
  if (Self.Length = 1) and not header then
    first := 0;

  // Форматируем значения и анализируем столбцы
  for var i := 0 to Self.Length - 1 do
  begin
    var row := Self[i];
    if row = nil then
      continue;

    texts[i] := new string[row.Length];
    var inSample := (i >= first) and (i < 100);

    for var j := 0 to row.Length - 1 do
    begin
      var o := object(row[j]);
      var s := '';
      var isNumeric := false;

      if o <> nil then
      begin
        case System.&Type.GetTypeCode(o.GetType) of

          TypeCode.Double, TypeCode.Single, TypeCode.Decimal:
          begin
            s := (o as IFormattable).ToString(
              fmt, CultureInfo.InvariantCulture);
            isNumeric := true;
          end;

          TypeCode.SByte, TypeCode.Byte,
          TypeCode.Int16, TypeCode.UInt16,
          TypeCode.Int32, TypeCode.UInt32,
          TypeCode.Int64, TypeCode.UInt64:
          begin
            s := o.ToString;
            isNumeric := not o.GetType.IsEnum;
          end;

          TypeCode.String:
          begin
            s := o.ToString;
            if inSample then
            begin
              var v := 0.0;
              isNumeric := System.Double.TryParse(s,
                NumberStyles.Float,
                CultureInfo.InvariantCulture, v)
                and not System.Double.IsNaN(v)
                and not System.Double.IsInfinity(v);
            end;
          end;

          else s := o.ToString;
        end;
      end;

      // Определяем характер содержимого столбца
      if inSample and (s.Trim <> '') then
        if isNumeric then
          hasNumber[j] := true
        else hasText[j] := true;

      // Заменяем управляющие символы видимыми последовательностями
      s := s.Replace(#13#10, '\n').Replace(#13, '\n')
        .Replace(#10, '\n').Replace(#9, '\t');

      texts[i][j] := s;
      widths[j] := Max(widths[j], s.Length);
    end;
  end;

  // Определяем выравнивание столбцов
  var alignRight := new boolean[n];
  for var j := 0 to n - 1 do
    alignRight[j] := hasNumber[j] and not hasText[j];

  // Вычисляем общую ширину таблицы
  var totalWidth := widths.Sum;
  if n > 1 then
    totalWidth += (n - 1) * separator.Length;

  // Выводим таблицу
  for var i := 0 to texts.Length - 1 do
  begin
    var row := texts[i];

    for var j := 0 to n - 1 do
    begin
      var s := '';
      if row <> nil then
        if j < row.Length then
          s := row[j];

      if j > 0 then
        Write(separator);

      if alignRight[j] and not (header and (i = 0)) then
        Write(s.PadLeft(widths[j]))
      else Write(s.PadRight(widths[j]));
    end;

    Println;

    if header and (i = 0) and (totalWidth > 0) then
      Println(''.PadRight(totalWidth, '-'));
  end;
end;  

// Read and validate the document without retaining an open archive or stream.
function LoadSheets(fileName: string): List<XmlElement>;
begin
  var doc := new XmlDocument;
  doc.XmlResolver := nil;
  doc.PreserveWhitespace := true;
  var archive := ZipFile.OpenRead(fileName);
  try
    var entry := archive.GetEntry('content.xml');
    if entry = nil then
      raise new InvalidDataException('ODS: content.xml is missing');
    if entry.Length > MaxXmlSize then
      raise new InvalidDataException('ODS: content.xml exceeds the size limit');
    var settings := new XmlReaderSettings;
    settings.DtdProcessing := DtdProcessing.Prohibit;
    settings.XmlResolver := nil;
    settings.MaxCharactersInDocument := MaxXmlSize;
    var stream := entry.Open;
    try
      var reader := XmlReader.Create(stream, settings);
      try
        doc.Load(reader);
      finally
        reader.Dispose;
      end;
    finally
      stream.Dispose;
    end;
  finally
    archive.Dispose;
  end;
  var ns := new XmlNamespaceManager(doc.NameTable);
  ns.AddNamespace('office', OfficeNS);
  ns.AddNamespace('table', TableNS);
  var spreadsheet := doc.SelectSingleNode('/office:document-content/office:body/office:spreadsheet', ns);
  if spreadsheet = nil then
    raise new InvalidDataException('ODS: office:spreadsheet is missing');
  Result := new List<XmlElement>;
  var names := new HashSet<string>(System.StringComparer.Ordinal);
  var nodes := spreadsheet.SelectNodes('table:table', ns);
  for var i := 0 to nodes.Count - 1 do
  begin
    var sheet := nodes[i] as XmlElement;
    var name := sheet.GetAttribute('name', TableNS);
    if (name = '') or not names.Add(name) then
      raise new InvalidDataException('ODS: missing or duplicate sheet name: ' + name);
    Result.Add(sheet);
  end;
end;

function ReadRepeat(e: XmlElement; attrName, ns: string): int64;
begin
  if not e.HasAttribute(attrName, ns) then
    exit(1);
  var n := int64(0);
  if not int64.TryParse(e.GetAttribute(attrName, ns), NumberStyles.Integer,
    CultureInfo.InvariantCulture, n) or (n <= 0) then
    raise new InvalidDataException('ODS: invalid repetition count: ' + attrName);
  Result := n;
end;

// Saturation is safe: a later nonempty cell/row beyond the limit is rejected.
// This also avoids overflow for huge trailing empty runs.
function AdvancePosition(pos, count: int64): int64;
begin
  if count > MaxCells + 1 - pos then
    Result := MaxCells + 1
  else Result := pos + count;
end;

procedure CheckTextSize(currentLength: integer; added: int64);
begin
  if added > MaxCellText - currentLength then
    raise new InvalidDataException('ODS: cell text exceeds the size limit');
end;

procedure AppendText(sb: StringBuilder; s: string);
begin
  CheckTextSize(sb.Length, s.Length);
  sb.Append(s);
end;

// Interpret text markup, not annotations, drawings or embedded tables.
procedure AppendInline(parent: XmlNode; sb: StringBuilder; depth: integer);
begin
  if depth > MaxDepth then
    raise new InvalidDataException('ODS: text nesting exceeds the limit');
  var node := parent.FirstChild;
  while node <> nil do
  begin
    case node.NodeType of
      XmlNodeType.Text, XmlNodeType.CDATA, XmlNodeType.Whitespace,
      XmlNodeType.SignificantWhitespace: AppendText(sb, node.Value);
      XmlNodeType.Element:
        if node.NamespaceURI = TextNS then
          case node.LocalName of
            's':
              begin
                var n := ReadRepeat(node as XmlElement, 'c', TextNS);
                CheckTextSize(sb.Length, n);
                sb.Append(char(32), integer(n));
              end;
            'tab': AppendText(sb, #9);
            'line-break': AppendText(sb, #10);
            else
              if (node.LocalName <> 'note') and (node.LocalName <> 'ruby-text') then
                AppendInline(node, sb, depth + 1);
          end;
    end;
    node := node.NextSibling;
  end;
end;

function ReadCellText(cell: XmlElement): string;
begin
  var sb := new StringBuilder;
  var first := true;
  var node := cell.FirstChild;
  while node <> nil do
  begin
    if (node.NamespaceURI = TextNS) and (node.LocalName = 'p') then
    begin
      if not first then
        AppendText(sb, #10);
      first := false;
      AppendInline(node, sb, 0);
    end;
    node := node.NextSibling;
  end;
  Result := sb.ToString;
end;

function RequiredValue(cell: XmlElement; name: string): string;
begin
  Result := cell.GetAttribute(name, OfficeNS);
  if Result = '' then
    raise new InvalidDataException('ODS: missing office:' + name);
end;

function ReadCellValue(cell: XmlElement): string;
begin
  case cell.GetAttribute('value-type', OfficeNS) of
    'float', 'percentage', 'currency': Result := RequiredValue(cell, 'value');
    'boolean':
      case RequiredValue(cell, 'boolean-value') of
        'true', '1': Result := 'true';
        'false', '0': Result := 'false';
        else raise new InvalidDataException('ODS: invalid boolean value');
      end;
    'date': Result := RequiredValue(cell, 'date-value');
    'time': Result := RequiredValue(cell, 'time-value');
    'string', '':
      if cell.HasAttribute('string-value', OfficeNS) then
        Result := cell.GetAttribute('string-value', OfficeNS)
      else Result := ReadCellText(cell);
    'void': Result := '';
    else raise new InvalidDataException('ODS: unsupported cell value type');
  end;
end;

// Only row containers defined by ODF are traversed; never nested tables.
procedure CollectRows(parent: XmlElement; rows: List<XmlElement>; depth: integer);
begin
  if depth > MaxDepth then
    raise new InvalidDataException('ODS: row nesting exceeds the limit');
  var node := parent.FirstChild;
  while node <> nil do
  begin
    if (node.NodeType = XmlNodeType.Element) and (node.NamespaceURI = TableNS) then
      case node.LocalName of
        'table-row': rows.Add(node as XmlElement);
        'table-rows', 'table-header-rows', 'table-row-group':
          CollectRows(node as XmlElement, rows, depth + 1);
      end;
    node := node.NextSibling;
  end;
end;

// Keep only runs containing values; empty runs advance the column position.
function ReadRow(row: XmlElement; var textBudget: int64): List<CellRun>;
begin
  Result := new List<CellRun>;
  var col := int64(0);
  var node := row.FirstChild;
  while node <> nil do
  begin
    if (node.NodeType = XmlNodeType.Element) and (node.NamespaceURI = TableNS) and
      ((node.LocalName = 'table-cell') or (node.LocalName = 'covered-table-cell')) then
    begin
      var cell := node as XmlElement;
      var nextCol := AdvancePosition(col, ReadRepeat(cell, 'number-columns-repeated', TableNS));
      if cell.LocalName = 'table-cell' then
      begin
        var value := ReadCellValue(cell);
        CheckTextSize(0, value.Length);
        if value <> '' then
        begin
          if nextCol > MaxColumns then
            raise new InvalidDataException('ODS: column count exceeds the limit');
          textBudget -= value.Length;
          if textBudget < 0 then
            raise new InvalidDataException('ODS: total cell text exceeds the size limit');
          var run := new CellRun;
          run.FirstCol := integer(col);
          run.LastCol := integer(nextCol - 1);
          run.Value := value;
          Result.Add(run);
        end;
      end;
      col := nextCol;
    end;
    node := node.NextSibling;
  end;
end;

function ReadSheet(sheet: XmlElement; var cellBudget, textBudget: int64): array of array of string;
begin
  var rows := new List<XmlElement>;
  CollectRows(sheet, rows, 0);
  var runs := new List<RowRun>;
  var rowIndex := int64(0);
  var height := 0;
  var width := 0;
  foreach var row in rows do
  begin
    var nextRow := AdvancePosition(rowIndex, ReadRepeat(row, 'number-rows-repeated', TableNS));
    var cells := ReadRow(row, textBudget);
    if cells.Count > 0 then
    begin
      if nextRow > MaxRows then
        raise new InvalidDataException('ODS: row count exceeds the limit');
      height := integer(nextRow);
      width := Max(width, cells[cells.Count - 1].LastCol + 1);
      if int64(height) * width > cellBudget then
        raise new InvalidDataException('ODS: materialized cell count exceeds the limit');
      var run := new RowRun;
      run.FirstRow := integer(rowIndex);
      run.LastRow := height - 1;
      run.Cells := cells;
      runs.Add(run);
    end;
    rowIndex := nextRow;
  end;
  cellBudget -= int64(height) * width;

  // Allocate the minimal rectangle from A1, with independent rows and no nil strings.
  var data: array of array of string := nil;
  SetLength(data, height);
  for var i := 0 to height - 1 do
  begin
    data[i] := new string[width];
    for var j := 0 to width - 1 do
      data[i][j] := '';
  end;
  foreach var row in runs do
    for var i := row.FirstRow to row.LastRow do
      foreach var cell in row.Cells do
        for var j := cell.FirstCol to cell.LastCol do
          data[i][j] := cell.Value;
  Result := data;
end;

function ReadSingleSheet(sheet: XmlElement): array of array of string;
begin
  var cellBudget := int64(MaxCells);
  var textBudget := int64(MaxText);
  Result := ReadSheet(sheet, cellBudget, textBudget);
end;

function ReadODS(fileName: string; sheetNum: integer): array of array of string;
begin
  var sheets := LoadSheets(fileName);
  if (sheetNum < 0) or (sheetNum >= sheets.Count) then
    raise new System.ArgumentOutOfRangeException('sheetNum', 'ODS: sheet does not exist');
  Result := ReadSingleSheet(sheets[sheetNum]);
end;

function ReadODS(fileName, sheetName: string): array of array of string;
begin
  foreach var sheet in LoadSheets(fileName) do
    if String.Equals(sheet.GetAttribute('name', TableNS), sheetName, StringComparison.Ordinal) then
      exit(ReadSingleSheet(sheet));
  raise new ArgumentException('ODS: sheet does not exist: ' + sheetName, 'sheetName');
end;

function ReadODSSheets(fileName: string): Dictionary<string, array of array of string>;
begin
  Result := new Dictionary<string, array of array of string>(StringComparer.Ordinal);
  var cellBudget := int64(MaxCells);
  var textBudget := int64(MaxText);
  foreach var sheet in LoadSheets(fileName) do
    Result.Add(sheet.GetAttribute('name', TableNS), ReadSheet(sheet, cellBudget, textBudget));
end;

function GetODSSheetNames(fileName: string): array of string;
begin
  Result := LoadSheets(fileName).Select(s -> s.GetAttribute('name', TableNS)).ToArray;
end;

// Exact integer conversion, including integral decimal/scientific notation.
// Do not round a fractional value through Double or Decimal.
function TryReadInteger(s: string; var value: integer): boolean;
begin
  if integer.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, value) then
    exit(true);
  var m := Regex.Match(s.Trim, '^([+-]?)([0-9]*)(?:\.([0-9]*))?(?:[eE]([+-]?[0-9]+))?\z');
  if not m.Success then
    exit(false);
  var frac := m.Groups[3].Value;
  var digits := m.Groups[2].Value + frac;
  if digits = '' then
    exit(false);
  var first := 1;
  while first <= digits.Length do
  begin
    if digits[first] <> '0' then
      break;
    first += 1;
  end;
  if first > digits.Length then
  begin
    value := 0;
    exit(true);
  end;
  var exponent := 0;
  if m.Groups[4].Success and not integer.TryParse(m.Groups[4].Value,
    NumberStyles.Integer, CultureInfo.InvariantCulture, exponent) then
    exit(false);
  var last := digits.Length;
  while digits[last] = '0' do
    last -= 1;
  var scale := int64(exponent) - frac.Length + digits.Length - last;
  var len := last - first + 1;
  if (scale < 0) or (len + scale > 10) then
    exit(false);
  var normalized := m.Groups[1].Value + digits.Substring(first - 1, len) + new string(char(48), integer(scale));
  Result := integer.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, value);
end;

function ConversionError(value, target: string; sheetNum, row, col: integer): FormatException;
begin
  // Avoid enormous exception messages for long invalid cell contents.
  if value.Length > 80 then
    value := value.Substring(0, 80) + '...';
  Result := new FormatException($'ODS: cannot convert "{value}" to {target} (sheet {sheetNum}, row {row}, column {col}; zero-based)');
end;

function ReadODSAsIntegers(fileName: string; sheetNum: integer): array of array of integer;
begin
  var data := ReadODS(fileName, sheetNum);
  SetLength(Result, data.Length);
  for var i := 0 to data.Length - 1 do
  begin
    Result[i] := new integer[data[i].Length];
    for var j := 0 to data[i].Length - 1 do
    begin
      var value := 0;
      if not TryReadInteger(data[i][j], value) then
        raise ConversionError(data[i][j], 'integer', sheetNum, i, j);
      Result[i][j] := value;
    end;
  end;
end;

function ReadODSAsReals(fileName: string; sheetNum: integer): array of array of real;
begin
  var data := ReadODS(fileName, sheetNum);
  SetLength(Result, data.Length);
  for var i := 0 to data.Length - 1 do
  begin
    Result[i] := new real[data[i].Length];
    for var j := 0 to data[i].Length - 1 do
    begin
      var value := 0.0;
      if not System.Double.TryParse(data[i][j], NumberStyles.Float,
        CultureInfo.InvariantCulture, value) or System.Double.IsNaN(value) or System.Double.IsInfinity(value) then
        raise ConversionError(data[i][j], 'real', sheetNum, i, j);
      Result[i][j] := value;
    end;
  end;
end;

end.

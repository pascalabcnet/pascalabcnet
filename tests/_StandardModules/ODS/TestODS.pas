uses ODS, System.Globalization, System.Threading, System.Threading.Tasks;
uses System;  


procedure Check(condition: boolean; message: string);
begin
  if not condition then
    raise new Exception('Test failed: ' + message);
end;

function Fixture(name: string): string := 'fixtures/' + name + '.ods';

// Error messages are also part of the regression checks.
procedure ExpectError(name: string; mode: integer; expected: string);
begin
  try
    case mode of
      0: ReadODS(Fixture(name));
      1: ReadODSAsIntegers(Fixture(name));
      2: ReadODSAsReals(Fixture(name));
      3: ReadODS(Fixture(name), -1);
      4: ReadODS(Fixture(name), 'Absent');
      5: ReadODS(Fixture(name), 999);
    end;
  except
    on e: Exception do
    begin
      Check((expected = '') or e.Message.Contains(expected), name + ': ' + e.Message);
      if (mode = 1) or (mode = 2) then
        Check(e is FormatException, name + ': expected FormatException');
      exit;
    end;
  end;
  raise new Exception('Expected exception: ' + name);
end;

begin
  var f := Fixture('geometry');
  var names := GetODSSheetNames(f);
  Check(names.SequenceEqual(['Empty', 'Data', 'Last']), 'sheet order');
  Check(ReadODS(f).Length = 0, 'empty first sheet');
  Check(ReadODSAsIntegers(f).Length = 0, 'empty integer sheet');
  Check(ReadODSAsReals(f).Length = 0, 'empty real sheet');
  var a := ReadODS(f, 1);
  Check(a.Length = 6, 'height');
  foreach var r in a do
    Check(r.Length = 5, 'rectangular result');
  Check(a[0].SequenceEqual(['', '', '', '', '']), 'leading empty row');
  Check(a[1].SequenceEqual(['', '10', '10', '', '20']), 'repeated cells');
  Check(a[2].SequenceEqual(a[1]), 'repeated row');
  Check(a[3].SequenceEqual(a[0]) and a[4].SequenceEqual(a[0]), 'internal empty rows');
  Check(a[5].SequenceEqual(['30', '', '40', '', '']), 'covered cell / padding');
  a[1][1] := 'changed';
  Check(a[2][1] = '10', 'independent repeated rows');
  Check(ReadODS(f, 'Data')[1][1] = '10', 'read by name');
  Check(ReadODS(f, 2)[0][0] = '7', 'index after empty sheet');
  var sheets := ReadODSSheets(f);
  Check(sheets.Count = 3, 'all sheets');
  Check(sheets['Empty'].Length = 0, 'empty sheet in dictionary');
  Check(sheets['Data'][5][2] = '40', 'dictionary data');
  ExpectError('geometry', 3, 'sheet');
  ExpectError('geometry', 4, 'sheet');
  ExpectError('geometry', 5, 'sheet');

  var t := ReadODS(Fixture('types'));
  Check(GetODSSheetNames(Fixture('types')).Length = 1, 'nested table is not a sheet');
  Check(t.Length = 1, 'nested table row ignored');
  Check(t[0].Length = 12, 'nested table cell ignored');
  Check(t[0][0] = '0.25', 'percentage');
  Check(t[0][1] = '12.5', 'currency');
  Check((t[0][2] = 'true') and (t[0][3] = 'false'), 'boolean');
  Check(t[0][4] = '2026-12-07', 'date');
  Check(t[0][5] = 'PT12H30M', 'time');
  Check(t[0][6] = '42', 'formula cached result');
  Check(t[0][7] = 'Привет   мир' + #9 + 'X' + #10 + 'Y' + #10 + 'Вторая строка', 'text markup');
  Check(t[0][8] = 'attribute', 'string-value');
  Check(t[0][9] = 'outer', 'nested table text ignored');
  Check(t[0][10] = '', 'formula without cached result');
  Check(t[0][11] = '5', 'position after empty formula');

  var savedCulture := Thread.CurrentThread.CurrentCulture;
  try
    foreach var culture in ['ru-RU', 'en-US'] do
    begin
      Thread.CurrentThread.CurrentCulture := new CultureInfo(culture);
      var ints := ReadODSAsIntegers(Fixture('integers'));
      Check(ints[0].SequenceEqual([0, 1000, 3, integer(-2147483647 - 1), 2147483647, 1, 0, -200]), 'exact integers: ' + culture);
      var reals := ReadODSAsReals(Fixture('reals'));
      Check(reals[0].SequenceEqual([0.25, -3.5, 0.001, 1000.0]), 'invariant reals: ' + culture);
      foreach var name in ['fraction', 'overflow', 'precision', 'negative_fraction', 'bad_text', 'comma', 'hole'] do
        ExpectError(name, 1, 'row 0, column 1');
      foreach var name in ['nonfinite', 'nan', 'real_overflow', 'bad_text', 'comma', 'hole'] do
        ExpectError(name, 2, 'row 0, column 1');
    end;
  finally
    Thread.CurrentThread.CurrentCulture := savedCulture;
  end;

  foreach var name in ['bad_repeat', 'bad_repeat_negative', 'bad_row_repeat'] do
    ExpectError(name, 0, 'repetition');
  foreach var name in ['too_wide', 'too_tall', 'too_many', 'too_much_text', 'too_large_xml'] do
    ExpectError(name, 0, 'limit');
  ExpectError('duplicate', 0, 'duplicate');
  ExpectError('missing', 0, 'content.xml');
  ExpectError('not_spreadsheet', 0, 'spreadsheet');
  foreach var name in ['bad_archive', 'bad_xml', 'dtd'] do
    ExpectError(name, 0, '');

  // Simultaneous reads of different files must not share archive/parser state.
  Parallel.For(0, 40, procedure(i: integer) ->
  begin
    if i mod 2 = 0 then
      Check(ReadODS(Fixture('geometry'), 2)[0][0] = '7', 'parallel geometry')
    else Check(ReadODSAsIntegers(Fixture('integers'))[0][1] = 1000, 'parallel integers');
  end);
  Println('All ODS tests passed');
end.

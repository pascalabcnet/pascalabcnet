// Вычисление сумм строк и столбцов.
uses ODS;

begin
  var a := ReadODSAsIntegers('numbers.ods');
  a.PrintTable;

  Println('Суммы строк:');
  a.Select(row -> row.Sum).Println;

  Println('Суммы столбцов:');
  for var j := 0 to a[0].Length - 1 do
    a.Sum(row -> row[j]).Print;
  Println;
end.

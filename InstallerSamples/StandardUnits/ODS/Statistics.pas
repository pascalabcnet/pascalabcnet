// Вычисление описательных статистик для каждого столбца измерений.
uses ODS;

begin
  var a := ReadODSAsReals('measurements.ods');

  for var j := 0 to a[0].Length - 1 do
  begin
    var col := a.Select(row -> row[j]).ToArray;
    Println($'Столбец {j + 1}:');
    Println('Минимум:', col.Min);
    Println('Максимум:', col.Max);
    Println('Среднее:', col.Average);
    Println;
  end;
end.

// Подсчёт строк, в которых все числа различны (задание 9 ЕГЭ).
uses ODS;

begin
  var a := ReadODSAsIntegers('numbers.ods');
  a.Count(row -> row.Distinct.Count = row.Length).Println;
end.

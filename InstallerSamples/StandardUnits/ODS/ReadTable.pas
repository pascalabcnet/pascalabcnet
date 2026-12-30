// Чтение и вывод электронной таблицы.
uses ODS;

begin
  var a: array of array of string := ReadODS('data.ods');
  a.PrintTable(header := True)    
end.

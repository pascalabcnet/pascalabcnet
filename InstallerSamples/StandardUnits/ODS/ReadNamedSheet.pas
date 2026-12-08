// Чтение листа по имени.
uses ODS;

begin
  var a := ReadODS('report.ods', 'Декабрь');
  foreach var row in a do
    row.Println;
end.

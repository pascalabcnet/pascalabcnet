// Чтение всех листов в порядке их следования в документе.
uses ODS;

begin
  var sheets := ReadODSSheets('report.ods');

  foreach var name in GetODSSheetNames('report.ods') do
  begin
    Println('Лист:', name);
    foreach var row in sheets[name] do
      row.Println;
    Println;
  end;
end.

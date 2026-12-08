// Read all sheets in their original order.
uses ODS;

begin
  var sheets := ReadODSSheets('report.ods');

  foreach var name in GetODSSheetNames('report.ods') do
  begin
    Println('Sheet:', name);
    foreach var row in sheets[name] do
      row.Println;
    Println;
  end;
end.

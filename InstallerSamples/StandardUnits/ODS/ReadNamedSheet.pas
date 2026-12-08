// Read a sheet by name.
uses ODS;

begin
  var a := ReadODS('report.ods', 'December');
  foreach var row in a do
    row.Println;
end.

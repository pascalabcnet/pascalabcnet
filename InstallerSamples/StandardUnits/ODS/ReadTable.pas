// Read and print a spreadsheet.
uses ODS;

begin
  var a := ReadODS('data.ods');
  foreach var row in a do
    row.Println;
end.

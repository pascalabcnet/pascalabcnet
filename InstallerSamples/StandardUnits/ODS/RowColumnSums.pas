// Calculate the sums of rows and columns.
uses ODS;

begin
  var a := ReadODSAsIntegers('numbers.ods');

  Println('Row sums:');
  a.Select(row -> row.Sum).Println;

  Println('Column sums:');
  for var j := 0 to a[0].Length - 1 do
    a.Sum(row -> row[j]).Print;
  Println;
end.

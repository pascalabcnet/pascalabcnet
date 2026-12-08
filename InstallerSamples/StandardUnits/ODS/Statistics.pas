// Compute descriptive statistics for each column of measurements.
uses ODS;

begin
  var a := ReadODSAsReals('measurements.ods');

  for var j := 0 to a[0].Length - 1 do
  begin
    var col := a.Select(row -> row[j]).ToArray;
    Println($'Column {j + 1}:');
    Println('Min:', col.Min);
    Println('Max:', col.Max);
    Println('Mean:', col.Average);
    Println;
  end;
end.

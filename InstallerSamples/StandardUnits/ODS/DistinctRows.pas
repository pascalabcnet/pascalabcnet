// Count rows containing only distinct numbers (EGE task 9).
uses ODS;

begin
  var a := ReadODSAsIntegers('numbers.ods');
  a.Count(row -> row.Distinct.Count = row.Length).Println;
end.

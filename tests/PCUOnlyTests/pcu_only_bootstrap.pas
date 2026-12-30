uses u_pcu_only_middle;

begin
  assert(Calculate(10) = 42);
  var rows: array of array of integer := Arr(Arr(10, 42), Arr(20));
  assert(rows.ReadPCUOnlyCell = 42);
  assert(rows.ReadPCUOnlyCell(0) = 10);
  assert(RowArrays(42).First[0] = 42);
end.

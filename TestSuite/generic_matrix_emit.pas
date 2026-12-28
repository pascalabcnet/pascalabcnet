// Exercise T[,] in the program itself even when PABCSystem.pcu is present.
function SameCell<T>(a, b: array[,] of T): boolean;
begin
  Result := a[0,0] = b[0,0];
end;

begin
  var a := new integer[1,1];
  var b := new integer[1,1];
  assert(SameCell(a,b));
  b[0,0] := 1;
  assert(not SameCell(a,b));
end.

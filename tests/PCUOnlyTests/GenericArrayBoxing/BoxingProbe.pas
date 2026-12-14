uses BoxingFixture;

begin
  var rows: array of array of integer;
  SetLength(rows, 1);
  rows[0] := Arr(42);
  var boxed := BoxFirst&<integer>(rows);
  if boxed = nil then
    raise new System.Exception('BoxFirst returned nil');
  if (boxed.GetType <> typeof(integer)) or (integer(boxed) <> 42) then
    raise new System.Exception('BoxFirst did not return a boxed integer equal to 42');
  Println('BOX_OK');
end.

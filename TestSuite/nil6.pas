var i: integer;
procedure p1<T>; where T: record;
begin
  var o: System.Nullable<T>;
  if nil = o then
    i := 1;
  if nil <> o then
    i := 2;
end;

begin
  p1&<integer>;
  assert(i = 1);
end.
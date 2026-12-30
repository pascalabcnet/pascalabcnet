//!Операции над размерными типами и nil недопустимы
procedure P<T>(x: T);
begin
  var y := x ?? x;
end;

begin
end.

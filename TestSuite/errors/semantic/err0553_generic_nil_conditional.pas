//!Операции над размерными типами и nil недопустимы
procedure P<T>(x: T);
begin
  var y := if 2 < 3 then x else nil;
end;

begin
end.

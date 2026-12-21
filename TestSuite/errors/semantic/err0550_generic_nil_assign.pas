//!Операции над размерными типами и nil недопустимы
procedure P<T>(x: T);
begin
  x := nil;
end;

begin
  P(1);
end.

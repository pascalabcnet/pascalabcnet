//!Операции над размерными типами и nil недопустимы
procedure P<T>(x: T); where T: System.IComparable<T>;
begin
  x := nil;
end;

begin
  P(1);
end.

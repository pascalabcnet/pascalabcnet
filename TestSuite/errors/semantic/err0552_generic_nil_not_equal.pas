//!Операции над размерными типами и nil недопустимы
procedure P<T>(x: T);
begin
  if nil <> x then
    Println(1);
end;

begin
end.

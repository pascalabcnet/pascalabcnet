//!Операции над размерными типами и nil недопустимы
procedure Take<T>(x: T);
begin
end;

procedure P<T>;
begin
  Take&<T>(nil);
end;

begin
end.

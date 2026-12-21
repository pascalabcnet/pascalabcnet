//!Нельзя использовать статические классы в качестве ограничений
type
  TStatic = static class
  end;

procedure P<T>();
  where T: TStatic;
begin
end;

begin
end.
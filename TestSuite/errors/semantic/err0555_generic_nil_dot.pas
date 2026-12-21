//!Левый операнд операции ?. должен иметь ссылочный тип
procedure P<T>(x: T);
begin
  var y := x?.Equals(x);
end;

begin
end.

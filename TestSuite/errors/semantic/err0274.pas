//!Переменные, параметры, поля не могут иметь тип, являющийся статическим классом
type TClass = static class
end;

begin
  var o: TClass;
end.
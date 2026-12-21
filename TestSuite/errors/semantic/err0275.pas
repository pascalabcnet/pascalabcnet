//!Переменные, параметры, поля не могут иметь тип, являющийся статическим классом
type TClass = static class
class f: TClass;
end;

begin
  
end.
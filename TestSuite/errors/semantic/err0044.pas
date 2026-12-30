//!Невозможно преобразовать выражение типа integer к не реализуемому этим типом интерфейсу IInt
type IInt = interface
end;

var a : integer;
    b : IInt;
    
begin
  b := a as IInt;
end.
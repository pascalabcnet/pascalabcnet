//!Не найден виртуальный метод с данными параметрами в базовом классе
type TBase = class
Test : integer;
end;

type TClass = class(TBase)
procedure Test;
begin
  inherited;
end;
end;
  
begin

end.
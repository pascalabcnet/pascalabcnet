//!Класс Cell не реализует метод get_State:integer интерфейса Icell
type
  Icell = interface
    property State: integer read write;
  end;

  Cell = class(Icell)
  end;

begin
end.
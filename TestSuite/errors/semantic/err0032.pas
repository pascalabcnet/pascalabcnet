//!Нельзя определять тело функции или процедуры интерфейса
type IInt = interface
procedure Test;
end;

procedure IInt.Test;
begin
end;

begin

end.
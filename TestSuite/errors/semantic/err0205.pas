//!Нельзя получить адрес выражения
type TClass = class
procedure Test;
begin
  var p := @self;
end;
end;

begin
end.
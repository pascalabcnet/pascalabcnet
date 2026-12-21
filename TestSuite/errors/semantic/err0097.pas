//!Нельзя изменять значение переменной цикла внутри этого цикла
procedure Test;
var i : integer;
begin
for i := 1 to 10 do
 i := i+1;
end;

begin
end.
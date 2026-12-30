//!Нельзя изменять значение переменной цикла внутри этого цикла
var i : integer;

begin
for i := 1 to 10 do
 Inc(i);
end.
//!Внутриблочные переменные не могут иметь те же имена, что и переменные из блока верхнего уровня
begin
  var s: string;
  if 'asd' is string(var s) then
    Print(1);
end.
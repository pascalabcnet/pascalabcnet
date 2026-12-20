//!Нельзя вычислить тип
function f<T>(n: T): integer;
begin
end;

begin
  var ttt := f; // падает!
end.
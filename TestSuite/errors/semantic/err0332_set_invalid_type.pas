//!Нельзя преобразовать тип array of real к set of integer
var r: real;

begin
  var s: set of integer;
  s := [2,4,r];
  Print(s);
end.
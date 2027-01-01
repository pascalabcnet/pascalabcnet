//!Нельзя преобразовать тип array of integer к IEnumerable<object>
begin
  var s: sequence of object;
  s := Arr(1,2,3);
  s.Print;
end.

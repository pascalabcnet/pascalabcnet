//!Нельзя преобразовать тип IEnumerable<integer> к IEnumerable<object>
begin
  var numbers: sequence of integer := Arr(1,2,3);
  var objects: sequence of object := numbers;
end.

//!Нельзя преобразовать тип array of Point к IEnumerable<object>
type Point = record
  X, Y: integer;
end;

begin
  var p: Point;
  var s: sequence of object := [p, p];
end.

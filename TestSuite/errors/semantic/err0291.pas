//!Выражение типа byte не может быть сопоставлено с образцом типа integer
begin
  var a: byte;
  var c := a is integer(var s);
end.
//!Операция '+' не применима к типам set of integer и array of real
begin
  var s: set of integer;
  s := s + [2.5];
  Print(s);
end.
//!Операции нельзя вызывать, используя данный синтаксис
begin 
  var (a, b) := (1, 2);
  integer.operator+=(a, b).Print;
end.
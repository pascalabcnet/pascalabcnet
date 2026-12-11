//!Неправильный размер типа string
type StringArr = array of string[1000];

begin
  var a := new StringArr;
end.
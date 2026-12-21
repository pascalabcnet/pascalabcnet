//!Нельзя преобразовать тип array[,] of integer к array of integer
begin
var a : array of integer := new integer[2,2]((1,2),(1,2));  
end.
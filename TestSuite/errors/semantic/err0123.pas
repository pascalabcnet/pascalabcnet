//!Нельзя преобразовать тип integer к char
uses GraphABC;
type TRec = record
a : integer;
b : array of char;
end;

var 
s : TRec := (a:2;b:(1,2,3));
begin
end.
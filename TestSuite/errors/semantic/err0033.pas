//!Mетод Test не является статическим для типа IInt
type IInt = interface
procedure Test;
end;

begin
IInt.Test;
end.
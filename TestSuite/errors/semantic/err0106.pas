//!Нельзя наследовать от типа (one,two)
type TEnum = (one, two);

type TDer = class(TEnum)
end;

begin
end.
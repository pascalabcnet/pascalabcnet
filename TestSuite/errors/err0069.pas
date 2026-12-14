//!Использование типа Void в данном контексте недопустимо
uses System;

type TClass<T> = class
end;

var t : TClass<void>;
begin

end.
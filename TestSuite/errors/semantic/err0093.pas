//!Конструктор не может быть абстрактным
type TClass = class
constructor Create; abstract;
end;

TClass2 = class(TClass)
end;

var t : TClass;

begin
end.
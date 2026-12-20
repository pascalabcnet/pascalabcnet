//!Использование статического класса в данном контексте недопустимо
type TClass = static class
end;

TGen<T> = class
end;

begin
var o: TGen<TClass>;
end.
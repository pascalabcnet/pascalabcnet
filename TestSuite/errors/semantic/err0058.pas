//!Совместное использование модификаторов virtual и override недопустимо
type TClass = class
destructor Destroy;
begin
end;
procedure Test; virtual; override;
begin
end;
end;

begin

end.
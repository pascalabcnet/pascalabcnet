//!Нельзя объявить указатель на запись, содержащую ссылочные поля
type TRec = record
a : System.AppDomain;
end;

var p : ^TRec;
begin

end.
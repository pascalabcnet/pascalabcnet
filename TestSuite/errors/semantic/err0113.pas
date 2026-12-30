//!Нельзя объявить указатель на запись, содержащую ссылочные поля
type TRec = record
a : System.AppDomain;
end;

type TRec2 = record
arr : TRec;
end;

var p : ^TRec2;
begin

end.
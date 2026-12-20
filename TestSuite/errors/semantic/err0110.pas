//!Недопустимая циклическая зависимость для указателей
type TRec = ^TRec2;
     TRec2 = ^TRec;

begin

end.
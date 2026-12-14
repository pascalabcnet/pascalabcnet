//!Циклическая зависимость в записи
type TRec<T> = record
a : TRec<T>;
end;

begin
end.
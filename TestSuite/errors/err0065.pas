//!Циклическая зависимость в записи
type TRec<T> = record
a : TRec<integer>;
end;

begin
end.
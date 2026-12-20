//!Циклическая зависимость в записи
type
  r1=record
    
    a :=default(r1);
    
  end;

begin end.
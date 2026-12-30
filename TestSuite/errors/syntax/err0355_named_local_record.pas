//!Вложенные записи не могут захватывать имена из неглобального контекста
type 
  A = class
    i: integer;
    procedure p;
    type b = record
      x := i;
    end;
    begin
    
    end;
  end;
  
begin
  
end.
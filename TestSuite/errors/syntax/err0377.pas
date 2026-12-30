//!Операция ?. не может располагаться в этом контексте
type
  t1 = class
    o: Object;
    property p1: string read o?.ToString;
  end;
  
begin 
end.
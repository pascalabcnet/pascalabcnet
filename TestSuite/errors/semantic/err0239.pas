//!Невозможно явно преобразовать тип function(a: real): real к типу I1
type
  I1 = interface 
  end;

begin
  (I1(System.Math.Sin)); 
end.
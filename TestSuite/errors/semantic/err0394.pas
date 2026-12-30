//!Нельзя преобразовать тип procedure к Action<integer>
type
  t1 = class
    
    static procedure operator+=(a: t1; d: System.Action<integer>) := exit;
    
  end;
  
begin
  var a := new t1;
  a += ()->Writeln(1);
end.
//!Класс t1 не реализует метод f1:Action интерфейса I1
type
  I1 = interface
    function f1: Action0;
  end;
  t1 = class(I1)
    public function f1: procedure := nil;
  end;

begin end.
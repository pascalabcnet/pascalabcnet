//!Тип параметра или возвращаемого значения не может быть описанием записи или описанием массива с границами
type
  t1 = class 
    
    constructor := exit;
    
    procedure p1(a: array of array of record end) := exit;
    
  end;

begin end.
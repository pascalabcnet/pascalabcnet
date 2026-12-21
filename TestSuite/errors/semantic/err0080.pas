//!Операции над размерными типами и nil недопустимы
type TRec = record
          a : integer;
          b : real;
        end;
            
type
  Node<T> = class
  a : T;
  procedure Test;
  begin
    a := nil;//?????????
  end;
  end;

var p : Node<TRec> := nil;
  
begin
p := new Node<TRec>();
p.a.a := 23;
p.Test;
end.
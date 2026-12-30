//!Класс t1<T> не реализует метод get_Current:T интерфейса IEnumerator<T>
type
  t1<T> = abstract class(System.Collections.Generic.IEnumerator<T>) 
    public property IEnumerator<integer>.Current: integer read 2;
    
  end;
  
begin end.
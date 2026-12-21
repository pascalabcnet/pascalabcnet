//!Обобщенная подпрограмма p1 не может быть аргументом
procedure p0<T>(p: T->());
begin
end;

procedure p1<T>(o: T);
begin
  
end;

begin
  p0(p1);
end.
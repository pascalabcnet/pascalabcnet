//!Использование типа Void в данном контексте недопустимо
  	 uses System;

function f(i: integer): void;
begin
end;

begin
  write(f(1));
end.
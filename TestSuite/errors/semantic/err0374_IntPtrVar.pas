//!Данный объект не может быть передан как var-параметр
uses System;

procedure p1(var a: IntPtr);
begin
end;   

begin
  p1(IntPtr.Zero);
end.
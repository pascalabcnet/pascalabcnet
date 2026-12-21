//!Недопустимо указывать имя модуля после external для подпрограмм, помеченных атрибутом DllImport
uses System;

[System.Runtime.InteropServices.DllImport('MyLib.dll')]
procedure Test; external 'MyLib.dll';

begin
  
end.
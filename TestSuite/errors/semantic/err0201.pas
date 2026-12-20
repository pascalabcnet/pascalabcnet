//!Атрибут DllImport неприменим к методам (только к external-подпрограммам)
uses System;

type TClass = interface

[System.Runtime.InteropServices.DllImport('MyLib.dll')]
procedure Test;
end;

begin
  
end.
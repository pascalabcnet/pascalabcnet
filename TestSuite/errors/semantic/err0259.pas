//!Указан недопустимый пользовательский атрибут: 'Для строки фиксированной длины требуется SizeConst.'
uses System.Runtime.InteropServices;

type
  t1 = class
    
    [MarshalAs(UnmanagedType.ByValTStr)]
    s: string;
    
  end;

begin end.
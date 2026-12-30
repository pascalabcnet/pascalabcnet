//!Генерик-записи не могут иметь атрибут LayoutKind.&Explicit
uses System.Runtime.InteropServices;

type
  [StructLayout(LayoutKind.&Explicit)]
  t1<T>=record
    
  end;

begin end.
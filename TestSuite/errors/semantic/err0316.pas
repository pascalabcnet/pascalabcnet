//!Количество параметров операции + должно равняться 2
type
  TClass = class
  end;

function operator+<T>(a, b, c, d: T): T; extensionmethod := default(T);

begin
end.
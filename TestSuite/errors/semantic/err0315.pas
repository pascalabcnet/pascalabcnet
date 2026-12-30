//!Количество параметров операции += должно равняться 2
type
  TClass = class
  end;

procedure operator+=(a, b, c, d: TClass); extensionmethod := exit;

begin
end.
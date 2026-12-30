//!Перегруженная операция должна быть статической функцией класса либо методом расширения
type
  T = class
    procedure operator+=(a, b:T) := exit;
  end;

begin
end.
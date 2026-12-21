//!Количество обобщённых параметров типа List должно быть равно 1
begin
  assert(typeof(List<,>).FullName = 'System.Collections.Generic.List`1');
end.
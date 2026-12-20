//!Нельзя преобразовать тип IEnumerator<byte> к IEnumerator<char>
begin
  var s: sequence of byte;
  var e: IEnumerator<char> := s.OrderBy(b->b).GetEnumerator;
end.
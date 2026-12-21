begin
  ''.Select{@(расширение sequence of char) function Select(selector: char -> word): sequence of word;@}(x->Ord(x));
  var s: string := '';
  s.Select{@(расширение sequence of char) function Select(selector: char -> word): sequence of word;@}(x->Ord(x));
  s.Select{@(расширение sequence of char) function Select(selector: char -> integer): sequence of integer;@}(x -> 1);
end.
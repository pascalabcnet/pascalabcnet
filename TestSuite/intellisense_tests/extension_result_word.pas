function f1<T1, T2>(self: sequence of T1; a: T2): T2; extensionmethod := default(T2);

begin
  var a: sequence of byte;
  a.Select{@(расширение sequence of byte) function Select(selector: byte -> word): sequence of word;@}(b -> word(b));
  var w{@var w: word;@} := a.f1{@(расширение sequence of byte) function f1(a: word): word;@}(word(0));
end.

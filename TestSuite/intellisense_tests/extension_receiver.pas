begin
  var s := 'буря мглою небо кроет';
  s.Select(c -> Succ(c)).JoinToString{@(расширение sequence of char) function JoinToString: string;@}.Print;
  var numbers := Seq(1,2);
  numbers.JoinToString{@(расширение sequence of integer) function JoinToString(delim: string): string;@}(',').Print;
end.

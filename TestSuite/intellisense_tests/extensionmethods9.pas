begin
  var ch: char;
  ch.IsDigit{@(расширение) function char.IsDigit: boolean;@};
  char.IsDigit{@static function char.IsDigit(c: char): boolean;@}(ch);
  var a: array of byte;
  var values: sequence of byte := a;
  values.Reverse{@(расширение sequence of byte) function Reverse: sequence of byte;@};
end.
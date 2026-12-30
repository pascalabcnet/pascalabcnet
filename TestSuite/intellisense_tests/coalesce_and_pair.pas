begin
  var s: string;
  var text{@var text: string@} := s ?? 'abc';
  var other{@var other: string@} := nil ?? 'abc';
  var n: integer?;
  var number{@var number: Nullable<integer>@} := n ?? 0;
  var pairValue{@var pairValue: KeyValuePair<integer, string>@} := 1 to (s ?? 'abc');
  var key{@var key: integer@} := pairValue.Key;
  var value{@var value: string@} := pairValue.Value;
  (text{@var text: string@}, other{@var other: string@}) := (other, text);
  var a := Arr(text, other);
  var last{@var last: string@} := a[^1];
end.

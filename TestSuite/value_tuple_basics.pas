function CreatePair: (integer, string) := (1, 'abc');

function EchoPair(pair: System.ValueTuple<integer, string>): System.ValueTuple<integer, string> := pair;

begin
  var pair: (integer, string) := EchoPair(CreatePair);
  var copy := pair;
  copy.Item1 := 2;
  copy[1] := 'xyz';
  assert(pair.Item1 = 1);
  assert(pair[1] = 'abc');

  var (number, name) := copy;
  assert(number = 2);
  assert(name = 'xyz');
  assert(copy = (2, 'xyz'));
  assert(copy <> pair);

  var fromRec: System.ValueTuple<integer, string> := Rec(3, 'def');
  assert(fromRec.Item1 = 3);
  assert(fromRec.Item2 = 'def');
end.

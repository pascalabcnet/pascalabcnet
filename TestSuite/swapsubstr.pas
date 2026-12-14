uses School;

begin
  var s := '2+3*4';
  SwapSubstr(s, '+', '*');
  assert(s = '2*3+4');

  s := 'a.b|c';
  s.SwapSubstr('.', '|');
  assert(s = 'a|b.c');

  s := 'a+b [x] a+b';
  SwapSubstr(s, 'a+b', '[x]');
  assert(s = '[x] a+b [x]');
  SwapSubstr(s, 'a+b', '[x]');
  assert(s = 'a+b [x] a+b');

  s := 'one two';
  SwapSubstr(s, 'one', 'two');
  assert(s = 'two one');
  SwapSubstr(s, 'one', 'three');
  assert(s = 'two one');
end.

uses School;

procedure Check(a: array of int64; expectedGCD, expectedLCM: int64);
begin
  var big := a.ConvertAll(x -> BigInteger(x));
  Assert(GCD(a) = expectedGCD, $'GCD int64: {a.JoinToString}');
  Assert(LCM(a) = expectedLCM, $'LCM int64: {a.JoinToString}');
  Assert(GCD(big) = expectedGCD, $'GCD BigInteger: {a.JoinToString}');
  Assert(LCM(big) = expectedLCM, $'LCM BigInteger: {a.JoinToString}');
end;

procedure CheckOverflow(action: procedure; name: string);
begin
  try
    action();
  except
    on System.OverflowException do exit;
  end;
  raise new System.Exception($'Expected overflow in {name}');
end;

begin
  var m := int64.MaxValue;
  Check(Arr(m, int64(2), int64(0)), 1, 0);
  Check(Arr(int64(0), m, int64(2)), 1, 0);
  Check(Arr(int64(6), int64(0), int64(5)), 1, 0);
  Check(Arr(int64(0), int64(0)), 0, 0);
  Check(Arr(int64(-5)), 5, 5);
  Check(Arr(int64(-4), int64(6), int64(8)), 2, 24);
  var x: int64 := 4000000000;
  Check(Arr(x, x), x, x);

  Assert(GCD(12, 18, 24) = 6);
  Assert(LCM(-4, 6, 8) = 24);
  Assert(LCM(Arr(BigInteger(m), BigInteger(2))) = BigInteger(m) * 2);

  CheckOverflow(() -> GCD(Arr(int64.MinValue)), 'GCD');
  CheckOverflow(() -> LCM(Arr(int64.MinValue)), 'LCM');
  CheckOverflow(() -> LCM(Arr(m, int64(2))), 'LCM');
end.

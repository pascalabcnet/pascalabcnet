uses School;

procedure Check(a, b, expectedGCD, expectedLCM: int64);
begin
  var gcd := НОД(a, b);
  var lcm := НОК(a, b);
  Assert(gcd = expectedGCD, $'НОД({a}, {b}) = {gcd}, ожидалось {expectedGCD}');
  Assert(lcm = expectedLCM, $'НОК({a}, {b}) = {lcm}, ожидалось {expectedLCM}');
  var (g, l) := НОДНОК(a, b);
  Assert(g = expectedGCD, $'НОДНОК({a}, {b}) вернула НОД {g}, ожидалось {expectedGCD}');
  Assert(l = expectedLCM, $'НОДНОК({a}, {b}) вернула НОК {l}, ожидалось {expectedLCM}');
end;

begin
  Check(-12, -18, 6, 36);
  Check(-18, -12, 6, 36);
  Check(-12, 18, 6, 36);
  Check(18, -12, 6, 36);
  Check(12, -18, 6, 36);
  Check(-18, 12, 6, 36);
  Check(12, 18, 6, 36);
  Check(18, 12, 6, 36);

  Check(0, 0, 0, 0);
  Check(0, 5, 5, 0);
  Check(5, 0, 5, 0);
  Check(0, -5, 5, 0);
  Check(-5, 0, 5, 0);

  Check(7, 7, 7, 7);
  Check(5, 7, 1, 35);
  Check(50000, 50001, 1, 2500050000);
end.

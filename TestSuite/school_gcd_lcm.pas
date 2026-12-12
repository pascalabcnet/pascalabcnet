uses School;

procedure Check(a, b, expectedGCD, expectedLCM: int64);
begin
  assert(НОД(a, b) = expectedGCD);
  assert(НОК(a, b) = expectedLCM);
  var (g, l) := НОДНОК(a, b);
  assert(g = expectedGCD);
  assert(l = expectedLCM);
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

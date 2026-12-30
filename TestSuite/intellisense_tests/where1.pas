//ä
function Test<T>(a, b: T): integer; where T:System.IComparable<T>;
begin
  var x: T;
  x.CompareTo{@function IComparable<T>.CompareTo(other: T): integer;@}(a);
end;

procedure Test2<T>(a, b: T); where T:System.IComparable<real>;
begin
  var x: T;
  x.CompareTo{@function IComparable<real>.CompareTo(other: real): integer;@}(a);
end;

begin
end.
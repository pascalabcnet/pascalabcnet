procedure CheckOutputSeq(a: sequence of integer);
begin
  assert(a.First = 1);
end;

procedure CheckOutputSeq(a: sequence of object);
begin
  assert(false);
end;

begin
  CheckOutputSeq(Arr(1,2,3));
end.

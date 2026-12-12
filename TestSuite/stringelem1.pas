

procedure Test(s : string);
begin
s[2] := 'w';
assert(s[2] = 'w');
end;

procedure Test2(var s : string);
begin
s[2] := 'w';
assert(s[2] = 'w');
end;

procedure Test3(s : string);
procedure Nested;
begin
s[2] := 'w';
assert(s[2] = 'w');
end;
begin
Nested;
assert(s='awc');
s[2] := 'z';
assert(s[2] = 'z');
end;

var s: string;
begin
  s := '123';
  Insert('sg',s,50);
  assert(s='123sg');
  assert(Copy(s,6,2)='');
  assert(Copy(s,2,1000)='23sg');
  assert(Copy(s,2,integer.MaxValue)='23sg');
  assert(Copy(s,5,integer.MaxValue)='g');
  assert(Copy(s,2,4)='23sg');
  assert(Copy(s,2,0)='');
  assert(Copy(s,0,2)='12');
  Delete(s,0,2); assert(s='123sg');
  Delete(s,6,2); assert(s='123sg');
  Delete(s,2,0); assert(s='123sg');
  Delete(s,5,integer.MaxValue); assert(s='123s');
  Delete(s,2,3); assert(s='1');
  s := '123sg';
  Delete(s,2,integer.MaxValue); assert(s='1');
  s := 'abc';
  Test(s); assert(s='abc');
  Test2(s); assert(s='awc');
end.
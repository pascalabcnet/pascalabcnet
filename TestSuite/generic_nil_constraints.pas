type
  TBase = class end;

procedure CheckClass<T>(x: T); where T: class;
begin
  assert(nil <> x);
  var y := if True then x else nil;
  assert(y <> nil);
  var z := y?.ToString();
  assert(z <> nil);
  y := nil;
  assert(y = nil);
  var w := y ?? x;
  assert(w <> nil);
end;

procedure CheckBase<T>(x: T); where T: TBase;
begin
  x := nil;
  assert(x = nil);
end;

function Zero<T>: T := default(T);

begin
  var obj := new TBase;
  CheckClass(obj);
  CheckBase(obj);
  assert(Zero&<integer>() = 0);
  assert(Zero&<TBase>() = nil);

  var n: System.Nullable<integer> := 1;
  n := nil;
  assert(nil = n);
  assert(n?.ToString() = nil);
end.

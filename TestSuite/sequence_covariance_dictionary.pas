function CloneDictionary<T,T1>(d: Dictionary<T,T1>): Dictionary<T,T1>;
begin
  Result := new Dictionary<T,T1>(d, d.Comparer);
end;

begin
  var d := new Dictionary<integer,string>;
  d.Add(1, 'one');
  var copyOfD := CloneDictionary(d);
  assert(copyOfD[1] = 'one');
  assert(copyOfD.Comparer = d.Comparer);
end.

function Make<T1>: List<T1>;
begin
  Result := new List{@constructor List<T1>;@}<T1>;
end;

begin
  var x := new List{@constructor List<integer>;@}<integer>;
end.

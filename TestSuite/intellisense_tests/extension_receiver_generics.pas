function Example{@(расширение) function List<T>.Example: T;@}<T>(self: List<T>): T; extensionmethod;
begin
  Result := self[0];
end;

function Project{@(расширение sequence of T) function Project<TKey>(selector: T -> TKey): TKey;@}<T,TKey>(self: sequence of T; selector: T -> TKey): TKey; extensionmethod;
begin
  Result := selector(self.First);
end;

function Combine{@(расширение sequence of (T, U)) function Combine<TResult>(selector: (T, U) -> TResult): TResult;@}<T,U,TResult>(self: sequence of (T,U); selector: (T,U) -> TResult): TResult; extensionmethod;
begin
  var x := self.First;
  Result := selector(x[0],x[1]);
end;

begin
end.

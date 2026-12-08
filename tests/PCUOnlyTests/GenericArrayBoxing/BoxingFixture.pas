unit BoxingFixture;

interface

function BoxFirst<T>(Self: array of array of T): object;

implementation

function BoxFirst<T>(Self: array of array of T): object;
begin
  var boxed := object(Self[0][0]);
  Result := boxed;
end;

end.

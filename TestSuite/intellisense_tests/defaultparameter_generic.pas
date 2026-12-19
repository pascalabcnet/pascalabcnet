function Choose<T>(value: T := default(T)): T := value;

function Use<T>(value: T): T := Choose{@function Choose<T>(value: T:=default(T)): T;@}&<T>();

begin
  Println(Use(1));
end.

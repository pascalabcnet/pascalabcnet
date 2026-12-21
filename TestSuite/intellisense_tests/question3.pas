function f1<T>(self: sequence of T; f: T->T): sequence of T; extensionmethod := self;

begin
  Arr(0)
  .f1(i -> 0=0?0:0 )
  .f1{@(расширение sequence of integer) function f1(f: integer -> integer): sequence of integer;@}(i->i)
end.
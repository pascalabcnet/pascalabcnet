begin
  var l := Lst(1,2,3,4);
  l.Count{@(расширение sequence of integer) function Count(predicate: integer -> boolean): integer;@}(i->i>2).Print;
  writeln(l.Count{@property List<integer>.Count: integer; virtual; readonly;@});
end.
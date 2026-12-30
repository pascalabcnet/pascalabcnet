procedure p1(b: byte);
begin
  {$ifdef def1}
  var x: integer;
  {$else}
  b{@параметр b: byte@}.ToString;
  {$endif}
end;

begin 
end.
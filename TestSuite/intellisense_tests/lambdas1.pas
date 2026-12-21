uses Graph3D, GraphWPFBase;
procedure p(f:complex->real);
begin
  
end;

procedure test;
begin
  var a := new System.Collections.Generic.List<string>();
  a.Add('abc');
  a.Add('def');
  var b := a.SelectMany(x{@параметр x: string@} -> x).Select(x{@параметр x: string@} -> x);
  foreach var c in b do
    writeln(c);
end;
begin
  var f1:complex->real:=x{@параметр x: Complex@}->Sqr(x.Real)+Sqr(x.Imaginary);
  var f2: function(c: complex): real := x{@параметр x: Complex@}->Sqr(x.Real)+Sqr(x.Imaginary);
  f1 := x{@параметр x: Complex@}->Sqr(x.Real)+Sqr(x.Imaginary);
  var f3:(real,complex)->real:=(y{@параметр y: real@},
  x{@параметр x: Complex@})->Sqr(x.Real)+Sqr(x.Imaginary);
  p(x{@параметр x: Complex@}->Sqr(x.Real)+Sqr(x.Imaginary));
  var f4: string->() := x{@параметр x: string@}->writeln(x);
  var f5: IntFunc := x{@параметр x: integer@}->x*4;
  var f6: RealFunc := x{@параметр x: real@}->x*4;
  Range(1,20).Select(x{@параметр x: integer@}->x*x).Println;
  MainWindow.Closed += procedure(sender,e{@параметр e: EventArgs@}) -> begin Halt; end;
  var s := ' hello  aha paap   zz ';
  s.ToWords.Where(w -> w{@параметр w: string@}.Inverse = w).
        OrderBy(s->s{@параметр s: string@}.Length).Println(',');
end.
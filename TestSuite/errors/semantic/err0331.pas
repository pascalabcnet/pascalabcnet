//!Нельзя обратиться к элементу перечисления через объект
type Foo = (One, Two, Three, Four);
begin
  print(Foo.One.Two.Three.Four.Four.Two.One);
end.
type
  Student = auto class
    name: string;
    programming, math, design: integer;
  end;

begin
  var a{@var a: array of Student;@} := Arr{@function Arr(params a: array of Student): array of Student;@}(new Student('Ivanov',9,8,3), new Student('Petrov',7,9,5), new Student('Orlov',10,9,8));
  var team{@var team: array of Student;@} := a.Permutations{@(расширение array of Student) function Permutations(m: integer): sequence of array of Student;@}(3)
    .MaxBy{@(расширение sequence of array of Student) function MaxBy(keySelector: (array of Student) -> integer): array of Student;@}(
      t -> t{@parameter t: array of Student;@}[0].programming + t[1].math + t[2].design);
  Println(team[0].name{@var Student.name: string;@});
end.

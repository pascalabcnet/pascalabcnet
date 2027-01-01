type
  Person = class end;
  Student = class(Person) end;

procedure CheckClass<T>(items: sequence of T); where T: class;
begin
  var objects: sequence of object := items;
  assert(objects.First <> nil);
end;

begin
  var numbers: sequence of integer := Arr(1,2,3);
  assert(numbers.First = 1);
  var boxed: object := numbers.First;
  assert(integer(boxed) = 1);

  var pupil := new Student;
  var people: sequence of Person := Arr(pupil);
  assert(people.First = pupil);
  var students: sequence of Student := Arr(pupil);
  people := students;
  assert(people.First = pupil);
  CheckClass(students);
end.

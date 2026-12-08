// Сортировка студентов по убыванию среднего балла.
uses ODS;

begin
  ReadODS('students.ods').Skip(1)
    .Select(row -> (row[0], row.Skip(1).Select(s -> s.ToInteger).Average))
    .OrderByDescending(t -> t.Item2)
    .Println;
end.

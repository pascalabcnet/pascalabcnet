// Вычисление суммарной выручки по каждому товару.
uses ODS;

begin
  var a := ReadODS('sales.ods').Skip(1);

  var revenue := a.GroupBy(row -> row[0])
    .Select(g -> (g.Key, g.Sum(row -> row[1].ToInteger * row[2].ToInteger)))
    .OrderByDescending(t -> t.Item2);

  foreach var t in revenue do
    Println(t.Item1, t.Item2);
end.

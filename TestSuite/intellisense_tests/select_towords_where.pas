##
var rows{@var rows: sequence of array of string;@} := ReadLines('freqs1.txt')
  .Select{@(расширение sequence of string) function Select(selector: string -> array of string): sequence of array of string;@}(s -> s.ToWords)
  .Where{@(расширение sequence of T) function Where<array of string>(predicate: (array of string) -> boolean): sequence of array of string;@}(
      ss -> ss{@parameter ss: array of string;@}[3] = 'noun');
var counts{@var counts: sequence of (char, integer);@} := rows
  .Select(ss -> ss[2])
  .GroupBy{@(расширение sequence of string) function GroupBy(keySelector: string -> char): sequence of IGrouping<char, string>;@}(s -> s.First)
  .Select{@(расширение sequence of IGrouping<char, string>) function Select(selector: IGrouping<char, string> -> (char, integer)): sequence of (char, integer);@}(
      g -> (g.Key, g.Count{@(расширение sequence of T) function Count<string>: integer;@}))
  .OrderByDescending{@(расширение sequence of (char, integer)) function OrderByDescending(keySelector: (char, integer) -> integer): IOrderedEnumerable<(char, integer)>;@}(t -> t[1])
  .Take(10)
  .PrintLines{@(расширение sequence of (char, integer)) function PrintLines(map: (char, integer) -> string): sequence of (char, integer);@}(t -> $'{t[0]} {t[1]}');

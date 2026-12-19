##
var s{@var s: ParallelQuery<integer>;@} := (1..10)
  .AsParallel{@(расширение sequence of integer) function AsParallel: ParallelQuery<integer>;@}
  .Where{@(расширение) function ParallelQuery<integer>.Where(predicate: integer -> boolean): ParallelQuery<integer>;@}(x -> true);
var raw: System.Collections.IEnumerable;
var q := raw.AsParallel{@(расширение) function IEnumerable.AsParallel: ParallelQuery;@};

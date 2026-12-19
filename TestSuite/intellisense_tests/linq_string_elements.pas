begin
  var s{@var s: string;@} := Arr('12', '34')
    .Select{@(расширение sequence of string) function Select(selector: string -> string): sequence of string;@}(x -> x)
    .Last{@(расширение sequence of T) function Last<string>: string;@}();
  '0 1'.Split(' ').Last{@(расширение sequence of T) function Last<string>: string;@}
    .Print{@(расширение) function string.Print: string;@};
  var matrix := Matr&<string>(1, 1, 'abc');
  var firstItem{@var firstItem: string;@} := matrix
    .Cast{@(расширение) function IEnumerable.Cast<string>: sequence of string;@}&<string>().First();
  var bytes := matrix.OfType{@(расширение) function IEnumerable.OfType<byte>: sequence of byte;@}&<byte>();
end.

function f1<T>(params a{@params a: array of T@}: array of T): sequence of T := new T[0];

begin
  var a{@var a: sequence of sequence of integer@} := f1(f1(0));
  
end.
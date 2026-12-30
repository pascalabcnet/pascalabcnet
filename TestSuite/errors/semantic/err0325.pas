//!Процедурный тип следует заменить именем типа в данном контексте
begin
  var a: sequence of (byte, procedure);
  a.Select(p -> p);
end.
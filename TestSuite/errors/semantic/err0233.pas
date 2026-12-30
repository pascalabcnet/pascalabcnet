//!ToString не объявлен в типе function(b: byte): byte
function f1(b:byte):byte; begin end;

begin
  var f := f1.ToString;
end.
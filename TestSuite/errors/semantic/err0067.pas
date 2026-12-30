//!Тип исключения должен быть System.Exception или его потомком
  	 type TClass = class
end;
begin
  try
    writeln(1);
  except
  on e:TClass do
  end;
end.
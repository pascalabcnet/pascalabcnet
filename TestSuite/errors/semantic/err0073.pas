//!Нельзя явно наследовать от System.ValueType (от него неявно наследуются все размерные типы)
  	 type TValueType = class(System.ValueType)
end;

begin

end.
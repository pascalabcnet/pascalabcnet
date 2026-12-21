//!Нельзя наследовать от функционального типа
  	 type TClass = class(System.Delegate)
end;

type TClass2 = class(System.MulticastDelegate)
end;

begin

end.
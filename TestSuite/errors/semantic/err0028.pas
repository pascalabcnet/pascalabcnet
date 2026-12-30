//!Данный объект не может быть передан как var-параметр
type TSet = set of integer;

procedure Test(var k : TSet);
begin

end;

const set1 : TSet = [1..3];

begin
Test(set1);
end.
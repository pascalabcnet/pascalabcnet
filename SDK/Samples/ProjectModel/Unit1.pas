unit Unit1;

interface

function MessageFromDll: string;

implementation

function MessageFromDll: string;
begin
  Result := SdkModelExample.Helper.Message;
end;

end.

begin
  {$ifdef DEBUG}
  Println('Configuration: Debug');
  {$else}
  Println('Configuration: Release');
  {$endif}
  Println('Assembly: ', System.Reflection.Assembly.GetExecutingAssembly.GetName.Name);
end.

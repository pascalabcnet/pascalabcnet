begin
  var t := typeof(object);
  var o := t.GetConstructor(System.Type.EmptyTypes).Invoke{@function ConstructorInfo.Invoke(parameters: array of Object): Object;@}(new object[0]);
end.
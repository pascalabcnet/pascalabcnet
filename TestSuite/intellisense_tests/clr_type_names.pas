begin
  var value := new Object;
  var equal := value.Equals{@function Object.Equals(obj: Object): boolean; virtual;@}(nil);
end.

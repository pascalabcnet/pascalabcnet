type
  MyAlias<T{@T в MyAlias<T>@}> = System.Collections.Generic.List<T{@T в MyAlias<T>@}>;
  MyComparableAlias<T> = System.IComparable{@interface IComparable<T>@}<T>;
  IEn<T> = interface
    function Value: T{@T в IEn<T>@};
  end;
  MyList<T> = class where T: class;
    value: T{@T в MyList<T> where T: class@};
  end;
  MyComparable<T> = class where T: System.IComparable<T>;
    value: T{@T в MyComparable<T> where T: IComparable<T>@};
  end;

function CheckOrdered<T>(self: sequence of T{@T в CheckOrdered<T> where T: IComparable<T>@}): boolean;
  extensionmethod; where T: System.IComparable<T>;
begin
  Result := true;
end;

///--
function Hidden<T{@T в Hidden<T>@}>(self: array[,] of T): array of T; extensionmethod := new T[0];
///--
function Hidden<T{@T в Hidden<T>@}>(self: array[,,] of T): array of T; extensionmethod := new T[0];

begin
end.

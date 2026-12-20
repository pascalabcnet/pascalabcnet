//!Не удалось загрузить тип "err0303.I1`1" из сборки "err0303, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null", поскольку он содержит рекурсивное универсальное определение.
type
  I0<T> = interface end;
  I1<T> = interface(I0<I1<I0<T>>>) end;

begin end.
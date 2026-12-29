// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)

namespace PascalABCCompiler
{
    // Вид внешней сущности, экспортируемой модулем
    public enum UsedUnitNameKind
    {
        Type,
        Function,
        Procedure,
        Variable,
        Constant,
        Event
    }
}

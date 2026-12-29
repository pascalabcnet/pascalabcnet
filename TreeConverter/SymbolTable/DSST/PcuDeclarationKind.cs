// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)

namespace PascalABCCompiler.PCU
{
    // Вид объявления в таблице имен PCU
    public enum PcuDeclarationKind : byte
    {
        None = 0,
        Type = 1,
        Function = 2,
        Procedure = 3,
        Variable = 4,
        Constant = 5,
        Event = 6
    }
}

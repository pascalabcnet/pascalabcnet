// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using PascalABCCompiler;
using PascalABCCompiler.Contracts.CodeCompletion;

namespace CodeCompletion
{
    
    internal static class UsedUnitNameKindMapper
    {
        /// <summary>
        /// Переводит scope в kind внешней сущности модуля
        /// </summary>
        public static UsedUnitNameKind FromScope(SymScope scope)
        {
            switch (scope.SymbolInfo.Kind)
            {
                case SymbolKind.Variable:
                    return UsedUnitNameKind.Variable;
                case SymbolKind.Constant:
                    return UsedUnitNameKind.Constant;
                case SymbolKind.Event:
                    return UsedUnitNameKind.Event;
                case SymbolKind.Method:
                    return scope is ProcScope procScope && procScope.return_type != null
                        ? UsedUnitNameKind.Function
                        : UsedUnitNameKind.Procedure;
                default:
                    // Типы (Class, Struct, Interface, Enum, Delegate, Type) и прочие сущности
                    return UsedUnitNameKind.Type;
            }
        }
    }
}

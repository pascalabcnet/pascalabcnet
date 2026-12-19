// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using PascalABCCompiler.PCU;
using PascalABCCompiler.TreeRealization;

namespace PascalABCCompiler
{
    // Переводит представления компилятора в вид внешней сущности модуля
    internal static class UsedUnitNameKindMapper
    {
        // Возвращает вид внешней сущности модуля по виду объявления из заголовка PCU
        public static UsedUnitNameKind FromPcuDeclarationKind(PcuDeclarationKind kind)
        {
            switch (kind)
            {
                case PcuDeclarationKind.Type:
                    return UsedUnitNameKind.Type;
                case PcuDeclarationKind.Function:
                    return UsedUnitNameKind.Function;
                case PcuDeclarationKind.Procedure:
                    return UsedUnitNameKind.Procedure;
                case PcuDeclarationKind.Variable:
                    return UsedUnitNameKind.Variable;
                case PcuDeclarationKind.Constant:
                    return UsedUnitNameKind.Constant;
                case PcuDeclarationKind.Event:
                    return UsedUnitNameKind.Event;
                default:
                    return UsedUnitNameKind.Type;
            }
        }

        // Возвращает вид внешней сущности модуля по её семантическому узлу
        public static UsedUnitNameKind FromDefinitionNode(definition_node node)
        {
            // Для PCU вид берем из заголовка PCU, не разворачивая полный семантический узел
            if (node is wrapped_definition_node wrappedNode)
            {
                // Синонимы типов не имеют вида в таблице имен PCU, считаем их типами
                if (wrappedNode.is_synonim)
                    return UsedUnitNameKind.Type;

                return FromPcuDeclarationKind(wrappedNode.declarationKind);
            }

            switch (node.general_node_type)
            {
                case general_node_type.variable_node:
                    return UsedUnitNameKind.Variable;
                case general_node_type.constant_definition:
                    return UsedUnitNameKind.Constant;
                case general_node_type.event_node:
                    return UsedUnitNameKind.Event;
                case general_node_type.function_node:
                    return ((function_node)node).return_value_type == null
                        ? UsedUnitNameKind.Procedure
                        : UsedUnitNameKind.Function;
                default:
                    // Типы (type_node, template_type, type_synonym) и прочие сущности
                    return UsedUnitNameKind.Type;
            }
        }
    }
}

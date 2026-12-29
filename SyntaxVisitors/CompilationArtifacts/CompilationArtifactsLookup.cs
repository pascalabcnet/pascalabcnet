// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System.Collections.Generic;

namespace PascalABCCompiler
{
    /// <summary>
    /// Поиск имён из используемых модулей в артефактах компиляции для конвертеров синтаксиса
    /// </summary>
    public sealed class CompilationArtifactsLookup
    {
        private readonly Dictionary<string, Dictionary<string, UsedUnitNameKind>> namesFromUsedUnits;

        public CompilationArtifactsLookup(CompilationArtifactsUsedBySyntaxConverters artifacts)
            : this(artifacts.NamesFromUsedUnits)
        {
        }

        public CompilationArtifactsLookup(Dictionary<string, Dictionary<string, UsedUnitNameKind>> namesFromUsedUnits)
        {
            this.namesFromUsedUnits = namesFromUsedUnits;
        }

        /// <summary>
        /// Возвращает вид внешней сущности по имени модуля и имени сущности; null, если сущность не найдена
        /// </summary>
        public UsedUnitNameKind? GetKind(string unitName, string name)
        {
            if (namesFromUsedUnits == null || unitName == null || name == null)
                return null;

            if (!namesFromUsedUnits.TryGetValue(unitName, out var namesFromUnit) || namesFromUnit == null)
                return null;

            return namesFromUnit.TryGetValue(name, out var kind) ? kind : (UsedUnitNameKind?)null;
        }

        /// <summary>
        /// Возвращает вид внешней сущности по имени среди всех используемых модулей; null, если имя не найдено
        /// </summary>
        public UsedUnitNameKind? GetKind(string name)
        {
            if (namesFromUsedUnits == null || name == null)
                return null;

            foreach (var namesFromUnit in namesFromUsedUnits.Values)
            {
                if (namesFromUnit != null && namesFromUnit.TryGetValue(name, out var kind))
                    return kind;
            }

            return null;
        }

        /// <summary>
        /// Возвращает вид внешней сущности по имени модуля и имени сущности; false, если сущность не найдена
        /// </summary>
        public bool TryGetKind(string unitName, string name, out UsedUnitNameKind kind)
        {
            var result = GetKind(unitName, name);
            kind = result.GetValueOrDefault();
            return result.HasValue;
        }

        /// <summary>
        /// Возвращает вид внешней сущности по имени среди всех используемых модулей; false, если имя не найдено
        /// </summary>
        public bool TryGetKind(string name, out UsedUnitNameKind kind)
        {
            var result = GetKind(name);
            kind = result.GetValueOrDefault();
            return result.HasValue;
        }
    }
}

// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.Text;
using Debugger;
using VisualPascalABCPlugins;

namespace VisualPascalABC
{
    internal sealed class SetValueView
    {
        private const int SlotsPerRead = 512;
        private const int InlineCount = 12;

        private readonly Value slots;
        private readonly int lastSlot;
        private readonly bool usesEntries;

        private SetValueView(Value slots, int lastSlot, int count, bool usesEntries)
        {
            this.slots = slots;
            this.lastSlot = lastSlot;
            this.usesEntries = usesEntries;
            Count = count;
        }

        internal int Count { get; }

        internal static bool IsSet(DebugType type)
        {
            return type.FullName.StartsWith("PABCSystem.NewSet<", StringComparison.Ordinal);
        }

        internal static SetValueView Read(Value value)
        {
            var hashSet = ReadField(value, "_hs");
            return hashSet == null ? null : ReadHashSet(hashSet);
        }

        internal static SetValueView ReadHashSet(Value hashSet)
        {
            if (hashSet.IsNull)
                return new SetValueView(null, 0, 0, false);

            // HashSet enumerates the allocated slots in order and skips removed entries.
            var slots = ReadField(hashSet, "m_slots");
            bool usesEntries = slots == null;
            if (usesEntries)
                slots = ReadField(hashSet, "_entries");
            if (slots == null)
                return null;

            var limit = ReadField(hashSet, usesEntries ? "_count" : "m_lastIndex");
            var size = ReadField(hashSet, usesEntries ? "_freeCount" : "m_count");
            if (!(limit?.PrimitiveValue is int lastSlot) || !(size?.PrimitiveValue is int count))
                return null;
            if (usesEntries)
                count = lastSlot - count;
            if (count < 0 || count > lastSlot || (count > 0 && (!slots.IsArray || lastSlot > slots.ArrayLenght)))
                return null;

            return new SetValueView(slots, lastSlot, count, usesEntries);
        }

        private static NamedValue ReadField(Value value, string name) => ReadDeclaredField(value, value.Type, name);

        internal static NamedValue ReadDeclaredField(Value value, DebugType type, string name)
        {
            foreach (var member in type.GetMember(name, BindingFlags.All))
                if (member is FieldInfo field)
                    return field.GetValue(value);
            return null;
        }

        private Value ReadSlot(int index)
        {
            var slot = slots.GetArrayElement((uint)index);
            var marker = ReadField(slot, usesEntries ? "Next" : "hashCode");
            if (!(marker?.PrimitiveValue is int flag))
                throw new InvalidOperationException("Cannot read the set entry.");
            if (flag < (usesEntries ? -1 : 0))
                return null;
            return ReadField(slot, usesEntries ? "Value" : "value")
                ?? throw new InvalidOperationException("Cannot read the set element.");
        }

        internal static string Describe(Value value)
        {
            try
            {
                var set = Read(value);
                return set?.Describe() ?? Unavailable;
            }
            catch (System.Exception)
            {
                return Unavailable;
            }
        }

        private string Describe()
        {
            if (Count > InlineCount)
                return "Count = " + Count;

            var result = new StringBuilder("{");
            int read = 0;
            for (int slot = 0; read < Count && slot < Math.Min(lastSlot, SlotsPerRead); slot++)
            {
                var element = ReadSlot(slot);
                if (element == null)
                    continue;
                if (read++ > 0)
                    result.Append(',');
                result.Append(DebugUtils.FormatPreviewElement(element));
            }
            return read == Count ? result.Append('}').ToString() : "Count = " + Count;
        }

        internal IList<IListItem> ReadPage(int slot = 0, int index = 0)
        {
            var items = new List<IListItem>();
            int end = slot + Math.Min(lastSlot - slot, SlotsPerRead);
            int firstIndex = index;
            try
            {
                if (index < Count && (slots.HasExpired || !slots.Process.IsPaused))
                    return items;
                for (; slot < end && index < Count && index - firstIndex < CollectionPageItem.PageSize; slot++)
                {
                    var element = ReadSlot(slot);
                    if (element != null)
                        items.Add(new ValueItem(element, "[" + index++ + "]", null));
                }
                if (index < Count && slot < lastSlot)
                    items.Add(new CollectionPageItem(() => ReadPage(slot, index)));
            }
            catch (System.Exception)
            {
                items.Add(new FixedItem(Unavailable, "", ""));
            }
            return items;
        }

        internal static string Unavailable => PascalABCCompiler.StringResources.Get("EXPR_VALUE_UNDEFINED_VALUE");
    }
}

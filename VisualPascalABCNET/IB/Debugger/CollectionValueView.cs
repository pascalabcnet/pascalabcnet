// Copyright (c) Ivan Bondarev, Stanislav Mikhalkovich (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)
using System;
using System.Collections.Generic;
using System.Text;
using Debugger;
using VisualPascalABCPlugins;

namespace VisualPascalABC
{
    internal sealed class CollectionPageItem : FixedItem
    {
        internal const int PageSize = 64;
        private const int MaxReadsPerPage = 512;
        private readonly Lazy<IList<IListItem>> nextPage;

        internal CollectionPageItem(Func<IList<IListItem>> readPage)
            : base(CodeCompletionProvider.ImagesProvider.IconNumberField, GetLabel(), "", "", true, null)
        {
            nextPage = new Lazy<IList<IListItem>>(readPage);
        }

        public override IList<IListItem> SubItems => nextPage.Value;

        internal static IList<IListItem> Start(Value owner, IEnumerable<IListItem> entries, uint count)
        {
            return ReadPage(owner, entries.GetEnumerator(), count);
        }

        private static IList<IListItem> ReadPage(Value owner, IEnumerator<IListItem> entries, uint remaining)
        {
            var items = new List<IListItem>();
            try
            {
                if (!owner.HasExpired && owner.Process.IsPaused)
                {
                    for (int reads = 0; remaining > 0 && items.Count < PageSize && reads < MaxReadsPerPage; reads++)
                    {
                        if (!entries.MoveNext())
                            throw new InvalidOperationException("The collection ended before its reported length.");
                        if (entries.Current == null)
                            continue; // An unused slot in a sparse collection.
                        items.Add(entries.Current);
                        remaining--;
                    }
                    if (remaining > 0)
                    {
                        items.Add(new CollectionPageItem(() => ReadPage(owner, entries, remaining)));
                        return items;
                    }
                }
            }
            catch (System.Exception)
            {
                items.Add(new FixedItem(SetValueView.Unavailable, "", ""));
            }
            entries.Dispose();
            return items;
        }

        private static string GetLabel()
        {
            const string key = "DEBUG_VIEW_MORE_ELEMENTS";
            string text = PascalABCCompiler.StringResources.Get(key);
            return text == key ? "Show more…" : text;
        }
    }

    internal static class ArrayValueView
    {
        internal static IList<IListItem> Read(Value array, Value wrapper = null)
        {
            uint length = array.ArrayLenght;
            return CollectionPageItem.Start(array, GetItems(array, wrapper, length), length);
        }

        private static IEnumerable<IListItem> GetItems(Value array, Value wrapper, uint length)
        {
            int index = 0;
            foreach (var element in GetElements(array, length))
                yield return wrapper == null ? new ValueItem(element, null) : new ArrayValueItem(element, null, wrapper, array, index++);
        }

        private static IEnumerable<NamedValue> GetElements(Value array, uint length)
        {
            uint[] dimensions = array.ArrayDimensions;
            var indices = new uint[dimensions.Length];
            for (uint position = 0; position < length; position++)
            {
                yield return array.GetArrayElement(indices);
                for (int dimension = indices.Length - 1; dimension >= 0; dimension--)
                {
                    if (++indices[dimension] < dimensions[dimension])
                        break;
                    indices[dimension] = 0;
                }
            }
        }

        internal static string Describe(Value array, bool pascalWrapper = false)
        {
            uint length = array.ArrayLenght;
            if (length > CollectionPageItem.PageSize)
                return "Length = " + length;

            bool parentheses = pascalWrapper || array.ArrayRank != 1;
            var text = new StringBuilder(parentheses ? "(" : "[");
            bool first = true;
            foreach (var element in GetElements(array, length))
            {
                if (!first)
                    text.Append(',');
                text.Append(DebugUtils.FormatPreviewElement(element));
                first = false;
            }
            return text.Append(parentheses ? ')' : ']').ToString();
        }
    }

    internal static class CollectionValueView
    {
        internal static int Count(Value value, DebugType type)
        {
            if (DebugUtils.IsSortedDictionary(type))
                value = Field(value, "_set");
            if (DebugUtils.IsDictionary(type))
                return Number(value, "_count", "count") - Number(value, "_freeCount", "freeCount");
            return Number(value, "_size", "_count", "count");
        }

        internal static IList<IListItem> Read(Value value, DebugType type)
        {
            if (IsHashSet(type))
                return SetValueView.ReadHashSet(value)?.ReadPage();
            int count = Count(value, type);
            if (count < 0)
                throw new InvalidOperationException("Invalid collection count.");
            return CollectionPageItem.Start(value, GetItems(value, type, count), (uint)count);
        }

        internal static bool IsHashSet(DebugType type)
        {
            return type.FullName.StartsWith("System.Collections.Generic.HashSet<", StringComparison.Ordinal);
        }

        private static NamedValue Field(Value value, params string[] names)
        {
            foreach (string name in names)
            {
                for (DebugType type = value.Type; type != null; type = type.BaseType)
                {
                    var field = SetValueView.ReadDeclaredField(value, type, name);
                    if (field != null)
                        return field;
                }
            }
            throw new InvalidOperationException("The collection field is unavailable.");
        }

        private static int Number(Value value, params string[] names) => (int)Field(value, names).PrimitiveValue;

        private static IEnumerable<IListItem> GetItems(Value value, DebugType type, int count)
        {
            if (count == 0)
                yield break;

            if (DebugUtils.IsDictionary(type) || DebugUtils.IsHashtable(type))
            {
                bool table = DebugUtils.IsHashtable(type);
                var modern = table ? null : SetValueView.ReadDeclaredField(value, value.Type, "_entries");
                var entries = modern ?? (table ? Field(value, "_buckets", "buckets") : Field(value, "entries"));
                uint end = table ? entries.ArrayLenght : (uint)Number(value, "_count", "count");
                int index = 0;
                for (uint slot = 0; slot < end; slot++)
                {
                    var entry = entries.GetArrayElement(slot);
                    if (!table && Number(entry, modern != null ? "next" : "hashCode") < (modern != null ? -1 : 0))
                    {
                        yield return null;
                        continue;
                    }
                    var key = Field(entry, "key");
                    if (table && (key.IsNull || key.IsReferenceEqual(entries)))
                    {
                        yield return null;
                        continue;
                    }
                    yield return new PairValueItem(key, Field(entry, table ? "val" : "value"), "[" + index++ + "]");
                }
            }
            else if (DebugUtils.IsSortedDictionary(type) || type.FullName.StartsWith("System.Collections.Generic.SortedSet<", StringComparison.Ordinal))
            {
                bool dictionary = DebugUtils.IsSortedDictionary(type);
                var node = Field(dictionary ? Field(value, "_set") : value, "root");
                var stack = new Stack<NamedValue>();
                int index = 0;
                while (!node.IsNull || stack.Count > 0)
                {
                    while (!node.IsNull)
                    {
                        stack.Push(node);
                        node = Field(node, "Left", "<Left>k__BackingField");
                    }
                    node = stack.Pop();
                    var item = Field(node, "Item", "<Item>k__BackingField");
                    string name = "[" + index++ + "]";
                    yield return dictionary ? (IListItem)new PairValueItem(Field(item, "key"), Field(item, "value"), name)
                        : new ValueItem(item, name, null);
                    node = Field(node, "Right", "<Right>k__BackingField");
                }
            }
            else if (DebugUtils.IsLinkedList(type))
            {
                var node = Field(value, "head");
                for (int i = 0; i < count; i++)
                {
                    yield return new ValueItem(Field(node, "item"), "[" + i + "]", null);
                    if (i + 1 < count)
                        node = Field(node, "next");
                }
            }
            else if (DebugUtils.IsSortedList(type))
            {
                var keys = Field(value, "keys");
                var values = Field(value, "values");
                for (uint i = 0; i < count; i++)
                    yield return new PairValueItem(keys.GetArrayElement(i), values.GetArrayElement(i), "[" + i + "]");
            }
            else
            {
                bool queue = DebugUtils.IsQueue(type);
                bool stack = DebugUtils.IsStack(type);
                var items = Field(value, queue || stack ? "_array" : "_items");
                uint head = queue ? (uint)Number(value, "_head") : 0;
                uint capacity = items.ArrayLenght;
                for (uint i = 0; i < count; i++)
                {
                    uint position = queue ? (head + i) % capacity : stack ? (uint)count - i - 1 : i;
                    yield return new ValueItem(items.GetArrayElement(position), "[" + i + "]", null);
                }
            }
        }
    }

    internal sealed class RawCollectionItem : FixedItem
    {
        private readonly Func<IList<IListItem>> read;

        internal RawCollectionItem(Func<IList<IListItem>> read)
            : base(-1, PascalABCCompiler.StringResources.Get("DEBUG_VIEW_RAW_VIEW"), "", "", true, null)
        {
            this.read = read;
        }

        public override IList<IListItem> SubItems => read();
    }
}

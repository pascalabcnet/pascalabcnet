using System;
using VisualPascalABCPlugins;

namespace ICSharpCode.TextEditor.Gui.CompletionWindow
{
    public partial class PABCNETCodeCompletionListView
    {
        private ICompletionData[] OrderItems(ICompletionData[] items, bool byDot, bool preserveOrder)
        {
            if (preserveOrder) return items;
            if (byDot && VisualPascalABC.VisualPABCSingleton.MainForm.UserOptions.ShowCompletionInfoByGroup)
                return SortByGroup(items);
            Array.Sort(items);
            return items;
        }

        private static bool SameEntry(ICompletionData a, ICompletionData b)
        {
            return a.Text == b.Text && a.ImageIndex == b.ImageIndex &&
                (a as IExternalCompletionItem)?.InsertionText == (b as IExternalCompletionItem)?.InsertionText;
        }

        internal bool ReplaceItems(ICompletionData[] items, bool preserveOrder, string prefix, int defaultIndex)
        {
            items = OrderItems(items, true, preserveOrder);
            bool identical = items.Length == completionData.Length;
            for (int i = 0; identical && i < items.Length; i++)
                identical = SameEntry(items[i], completionData[i]) && items[i].Description == completionData[i].Description;
            if (identical) return false;

            var selected = SelectedCompletionData;
            int row = selectedItem - firstItem;
            completionData = items;
            cache.Clear();
            for (int i = 0; i < items.Length; i++) cache.Add(items[i], i);
            selectedItem = selected == null ? -1 : Array.FindIndex(items, item => SameEntry(selected, item));
            int visible = Math.Min(items.Length, VisualPascalABC.Constants.CompletionWindowMaxListLength);
            if (selectedItem >= 0)
                firstItem = Math.Max(0, Math.Min(items.Length - visible, selectedItem - row));
            else
            {
                firstItem = 0;
                FirstInsert = false;
                if (prefix.Length > 0) SelectItemWithStart(prefix);
                else SelectIndex(Math.Max(0, defaultIndex));
                firstItem = Math.Max(0, Math.Min(items.Length - visible, firstItem));
            }
            Invalidate();
            return true;
        }
    }

    public partial class PABCNETCodeCompletionWindow
    {
        internal void RefreshItems(ICompletionDataProvider provider, ICompletionData[] items, bool preserveOrder)
        {
            if (IsDisposed || codeCompletionListView == null || items == null || items.Length == 0) return;
            int offset = control.ActiveTextAreaControl.Caret.Offset;
            if (offset < startOffset || offset > endOffset || offset > control.Document.TextLength) return;
            string prefix = control.Document.GetText(startOffset, offset - startOffset);
            var oldDescription = codeCompletionListView.SelectedCompletionData?.Description;
            if (!codeCompletionListView.ReplaceItems(items, preserveOrder, prefix, provider.DefaultIndex)) return;

            dataProvider = provider;
            completionData = items;
            int limit = VisualPascalABC.Constants.CompletionWindowMaxListLength;
            inScrollUpdate = true;
            try
            {
                vScrollBar.Maximum = items.Length - 1;
                vScrollBar.Visible = items.Length > limit;
                vScrollBar.Value = codeCompletionListView.FirstItem;
            }
            finally { inScrollUpdate = false; }
            UpdateCompletionSize(preserveOrder);
            if (oldDescription != codeCompletionListView.SelectedCompletionData?.Description)
                CodeCompletionListViewSelectedItemChanged(this, EventArgs.Empty);
        }
    }
}

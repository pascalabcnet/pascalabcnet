#if !PABC_LINUX_PLUGIN
using System;
using System.Drawing;
using System.Windows.Forms;
namespace VisualPascalABCPlugins
{
    internal sealed class Net10PlatformMenu : IDisposable
    {
        internal ToolStripMenuItem Root { get; } = new ToolStripMenuItem("Платформа") { Name = "CompilePlatformMenu" };
        internal ToolStripMenuItem Legacy { get; } = new ToolStripMenuItem(".NET Framework") { Name = "CompileFrameworkPlatform", Checked = true };
        private readonly ToolStripMenuItem modern;
        private readonly ContextMenuStrip statusMenu = new ContextMenuStrip { Name = "CompilePlatformStatusMenu" };
        private readonly ToolStripMenuItem statusModern;
        private readonly ToolStripMenuItem statusLegacy;
        internal Net10PlatformMenu(ToolStripMenuItem modern, Action<bool> select)
        {
            this.modern = modern;
            Root.DropDownItems.Add(modern); Root.DropDownItems.Add(Legacy);
            modern.Click += (sender, e) => select(true);
            Legacy.Click += (sender, e) => select(false);
            statusModern = new ToolStripMenuItem(modern.Text);
            statusLegacy = new ToolStripMenuItem(Legacy.Text);
            statusModern.Click += (sender, e) => select(true);
            statusLegacy.Click += (sender, e) => select(false);
            statusMenu.Items.AddRange(new ToolStripItem[] { statusModern, statusLegacy });
            SetSelected(modern.Checked);
        }

        internal void SetSelected(bool value)
        {
            modern.Checked = statusModern.Checked = value;
            Legacy.Checked = statusLegacy.Checked = !value;
        }

        internal void SetAvailable(bool idle, bool runtimeAvailable)
        {
            Root.Enabled = idle;
            modern.Enabled = statusModern.Enabled = idle && runtimeAvailable;
            Legacy.Enabled = statusLegacy.Enabled = idle;
        }

        internal void ShowFromStatus(ToolStripItem anchor)
        {
            if (anchor.Owner is ToolStrip strip)
                statusMenu.Show(strip, new Point(anchor.Bounds.Right, anchor.Bounds.Top), ToolStripDropDownDirection.AboveLeft);
        }

        public void Dispose()
        {
            statusMenu.Dispose();
            Root.Dispose();
        }
    }
}
#endif

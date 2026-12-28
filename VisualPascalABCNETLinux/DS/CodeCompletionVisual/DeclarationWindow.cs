using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using ICSharpCode.TextEditor.Util;

namespace ICSharpCode.TextEditor.Gui.CompletionWindow
{
    // Form.Show takes focus in Mono despite ShowWithoutActivation.
    public sealed class DeclarationWindow : Component, IDeclarationViewWindow
    {
        private readonly Form owner;
        private readonly ToolTip toolTip;
        private HoverPopup hoverPopup;
        private sealed class HoverPopup : PassivePopupWindow
        {
            private readonly DeclarationWindow window;

            internal HoverPopup(DeclarationWindow window) { this.window = window; }

            internal void Display(Rectangle bounds)
            {
                Bounds = bounds;
                ShowPassiveWindow();
                Refresh();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                window.PaintDescription(e.Graphics, ClientRectangle);
            }
        }
        private readonly Control layout;
        private string description;
        private bool visible;
        public bool in_completion_list;
        public event EventHandler VisibleChanged;

        public DeclarationWindow(Form parent)
        {
            owner = parent ?? throw new ArgumentNullException(nameof(parent));
            // The painter needs a control for layout/FindForm, but must never
            // resize the editor or the native tooltip from its Draw callback.
            layout = new Control { Visible = false, TabStop = false, Font = VisualPascalABC.Constants.CompletionFont };
            owner.Controls.Add(layout);
            toolTip = new ToolTip {
                OwnerDraw = true, ShowAlways = true,
                UseAnimation = false, UseFading = false
            };
            toolTip.Popup += MeasureTip;
            toolTip.Draw += DrawTip;
            owner.Deactivate += OwnerUnavailable;
            owner.Resize += OwnerUnavailable;
            owner.FormClosed += OwnerUnavailable;
            owner.Disposed += OwnerDisposed;
        }

        public Font Font { get { return layout.Font; } set { layout.Font = value; } }
        public Point Location { get { return layout.Location; } set { layout.Location = value; } }
        public int Width { get { return layout.Width; } }
        public Size ClientSize { get { return layout.ClientSize; } }
        public Rectangle Bounds { get { return new Rectangle(Location, ClientSize); } }
        public bool Visible { get { return visible; } }
        public bool IsDisposed { get; private set; }

        public string Description
        {
            get { return description; }
            set { SetDescription(value, null); }
        }

        internal void ShowHover(string value, Point screenMousePosition)
        {
            SetDescription(value, screenMousePosition);
        }

        private void SetDescription(string value, Point? hoverAnchor)
        {
            Hide();
            description = TrimDescription(value);
            if (!string.IsNullOrEmpty(description)) ShowDeclarationViewWindow(hoverAnchor);
        }

        private string TrimDescription(string value)
        {
            if (!in_completion_list || value == null) return value;
            int end = value.Length;
            foreach (string tag in new[] { "<returns>", "<params>" }) {
                int index = value.IndexOf(tag, StringComparison.Ordinal);
                if (index >= 0) end = Math.Min(end, index);
            }
            return value.Substring(0, end).TrimEnd();
        }

        public void ShowDeclarationViewWindow()
        {
            ShowDeclarationViewWindow(null);
        }

        private void ShowDeclarationViewWindow(Point? hoverAnchor)
        {
            if (IsDisposed || owner.IsDisposed || !owner.Visible || string.IsNullOrEmpty(description)) return;
            // Hide before each Show: Mono otherwise hooks owner events again.
            Hide();
            using (Graphics graphics = owner.CreateGraphics())
                TipPainterTools.GetDrawingSizeHelpTipFromCombinedDescription(
                    layout, graphics, Font, null, description, -1, -1, false);
            Point location = Location;
            Rectangle area = Screen.GetWorkingArea(hoverAnchor ?? location);
            if (hoverAnchor is Point pointer)
            {
                int gap = Math.Max(4, Font.Height / 2);
                location = new Point(pointer.X + gap, pointer.Y + Font.Height);
                if (location.Y + ClientSize.Height > area.Bottom)
                    location.Y = pointer.Y - ClientSize.Height - gap;
            }
            Location = new Point(Math.Max(area.Left, Math.Min(location.X, area.Right - Width)),
                Math.Max(area.Top, Math.Min(location.Y, area.Bottom - ClientSize.Height)));
            if (hoverAnchor.HasValue && VisualPascalABC.Tools.IsUnix())
            {
                // Keep one native window across hover requests, including moves between words.
                if (hoverPopup == null) hoverPopup = new HoverPopup(this);
                hoverPopup.Display(Bounds);
                SetVisible(hoverPopup.Visible);
                return;
            }
            toolTip.Show(description, owner, GetToolTipPosition());
            SetVisible(true);
        }

        private Point GetToolTipPosition()
        {
            if (VisualPascalABC.Tools.IsUnix())
                return owner.PointToClient(Location);

            // Windows ToolTip.Show offsets from the window frame, including the title bar.
            Point origin = owner.Parent?.PointToScreen(owner.Location) ?? owner.Location;
            return new Point(Location.X - origin.X, Location.Y - origin.Y);
        }

        public void Hide()
        {
            if (IsDisposed) return;
            hoverPopup?.Hide();
            // In particular, do not ask for owner.Handle from its Disposed event.
            if (!owner.IsDisposed && owner.IsHandleCreated) toolTip.Hide(owner);
            SetVisible(false);
        }

        private void SetVisible(bool value)
        {
            if (visible == value) return;
            visible = value;
            VisibleChanged?.Invoke(this, EventArgs.Empty);
        }

        private void MeasureTip(object sender, PopupEventArgs e)
        {
            e.ToolTipSize = layout.ClientSize;
        }

        private void DrawTip(object sender, DrawToolTipEventArgs e)
        {
            PaintDescription(e.Graphics, e.Bounds);
        }

        private void PaintDescription(Graphics graphics, Rectangle bounds)
        {
            graphics.Clear(SystemColors.Info);
            if (string.IsNullOrEmpty(description)) return;
            TipPainterTools.DrawHelpTipFromCombinedDescription(
                layout, graphics, Font, null, description, -1, -1, false);
            graphics.DrawRectangle(Pens.Black, bounds.X, bounds.Y,
                bounds.Width - 1, bounds.Height - 1);
        }

        private void OwnerUnavailable(object sender, EventArgs e) { Hide(); }
        private void OwnerDisposed(object sender, EventArgs e) { Dispose(); }
        public void CloseDeclarationViewWindow() { Dispose(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed) {
                Hide();
                IsDisposed = true;
                owner.Deactivate -= OwnerUnavailable;
                owner.Resize -= OwnerUnavailable;
                owner.FormClosed -= OwnerUnavailable;
                owner.Disposed -= OwnerDisposed;
                hoverPopup?.Dispose();
                toolTip.Dispose();
                layout.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}


using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ClaudeLimit
{
    /// <summary>The card that opens above a widget, with a limits page and a settings page.</summary>
    class PanelForm : Form
    {
        readonly ViewState state;
        readonly PanelActions actions;
        /// <summary>Windows 11 rounds the corners and adds a border and shadow itself.</summary>
        static readonly bool Windows11 = Environment.OSVersion.Version.Build >= 22000;

        List<Hit> hits = new List<Hit>();
        TaskbarWidget owner;
        Rectangle anchor;
        float scale = 1;
        bool settingsPage, choosingColor;
        int hovered = -1, focus = -1;
        DateTime closedAt;

        public PanelForm(ViewState viewState, PanelActions panelActions)
        {
            state = viewState;
            actions = panelActions;
            actions.OpenSettings = () => GoTo(true);
            actions.Back = () => GoTo(false);
            actions.PickColor = PickColor;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Text = "Claude Limit Widget";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80;                       // WS_EX_TOOLWINDOW: not in Alt+Tab
                if (!Windows11) p.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var round = 2;
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4); // DWMWA_WINDOW_CORNER_PREFERENCE
        }

        public void Toggle(TaskbarWidget widget)
        {
            // Clicking the widget while open deactivates (closes) the panel first; do not reopen it.
            // A widget on another monitor moves the panel there instead.
            if (owner == widget && (Visible || DateTime.UtcNow - closedAt < TimeSpan.FromMilliseconds(400))) { Hide(); return; }
            Open(widget, false);
        }

        public void Open(TaskbarWidget widget, bool settings)
        {
            owner = widget;
            anchor = widget.Bounds;
            scale = widget.Scale;
            settingsPage = settings;
            hovered = focus = -1;
            FitToContent();
            Show();
            Invalidate();
            Native.SetForegroundWindow(Handle);
        }

        void GoTo(bool settings)
        {
            settingsPage = settings;
            hovered = focus = -1;
            Invalidate();
        }

        void PickColor()
        {
            using (var dialog = new ColorDialog { FullOpen = true, Color = state.Settings.Custom })
            {
                choosingColor = true;
                try
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        actions.Change(s => { s.Custom = dialog.Color; s.Palette = "custom"; });
                }
                finally { choosingColor = false; }
            }
            Activate();
        }

        float DrawPage(Ui ui) { return settingsPage ? Draw.SettingsPage(ui, state, actions) : Draw.LimitsPage(ui, state, actions); }

        void FitToContent()
        {
            float height;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp)) height = DrawPage(new Ui { G = g, T = state.PanelTheme });
            var size = new Size((int)Math.Round(Draw.PanelWidth * scale), (int)Math.Round(height * scale));
            var target = ClaudeLimit.Layout.Panel(Screen.FromRectangle(anchor).Bounds, anchor, size, (int)(12 * scale));
            if (Bounds != target) Bounds = target;
        }

        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            base.OnInvalidated(e);
            if (Visible) FitToContent();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            e.Graphics.ScaleTransform(scale, scale);
            var p = PointToClient(Cursor.Position);
            var ui = new Ui { G = e.Graphics, T = state.PanelTheme, Mouse = new PointF(p.X / scale, p.Y / scale), Focus = focus };
            DrawPage(ui);
            hits = ui.Hits;
            if (Windows11) return;
            e.Graphics.ResetTransform();
            using (var pen = new Pen(state.PanelTheme.Track)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        int HitAt(Point p) { return hits.FindIndex(h => h.Area.Contains(p.X / scale, p.Y / scale)); }

        void Run(int index)
        {
            if (index < 0 || index >= hits.Count || hits[index].Run == null) return;
            hits[index].Run();
            Invalidate();
        }

        void SetHover(int index)
        {
            if (index == hovered) return;
            hovered = index;
            Cursor = index < 0 ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { SetHover(HitAt(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { SetHover(-1); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            focus = -1;
            Run(HitAt(e.Location));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            switch (key)
            {
                case Keys.Escape: if (settingsPage) GoTo(false); else Hide(); return true;
                case Keys.Tab: if (hits.Count > 0) focus = (focus + 1) % hits.Count; Invalidate(); return true;
                case Keys.Shift | Keys.Tab: if (hits.Count > 0) focus = focus <= 0 ? hits.Count - 1 : focus - 1; Invalidate(); return true;
                case Keys.Enter:
                case Keys.Space: Run(focus); return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (choosingColor) return;
            closedAt = DateTime.UtcNow;
            Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
    }
}

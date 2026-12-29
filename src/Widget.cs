using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace ClaudeLimit
{
    /// <summary>A transparent child window living inside one taskbar.</summary>
    class TaskbarWidget : NativeWindow
    {
        public event Action Clicked, RightClicked;
        public Rectangle Bounds { get; private set; }
        public float Scale { get; private set; }

        static readonly TimeSpan ClockCheckInterval = TimeSpan.FromSeconds(15);

        readonly IntPtr bar;
        ViewState state;
        bool hover, vertical;
        string drawn;

        // Secondary taskbars only; written by a worker thread.
        volatile int clockOffset = -1;
        volatile bool measuring;
        DateTime measuredAt;

        public TaskbarWidget(IntPtr taskbar) { bar = taskbar; Scale = 1; }

        public void Update(ViewState v)
        {
            state = v;
            // Explorer destroys the window with its taskbar; Handle then resets to zero and we re-embed.
            var barRect = Native.WindowRect(bar);
            if (barRect.IsEmpty) return;
            Scale = Math.Max(96, Native.GetDpiForWindow(bar)) / 96f;
            vertical = barRect.Height > barRect.Width;
            var trayStart = TrayStart(barRect);
            if (trayStart == null) return;

            if (Handle == IntPtr.Zero)
            {
                drawn = null;
                hover = false;
                CreateHandle(new CreateParams
                {
                    Caption = "ClaudeLimitWidget",
                    Parent = bar,
                    Style = unchecked((int)0x54000000),   // WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS
                    ExStyle = 0x08080000,                 // WS_EX_LAYERED | WS_EX_NOACTIVATE
                    Width = 1, Height = 1
                });
            }

            Place(barRect, trayStart.Value);
            Paint();
        }

        /// <summary>
        /// Left edge of the tray/clock area (top edge on a vertical taskbar), or null while it is not known yet.
        /// </summary>
        int? TrayStart(Rectangle barRect)
        {
            // Primary taskbars have a tray window; Windows 10 secondary taskbars have a clock window.
            foreach (var cls in new[] { "TrayNotifyWnd", "ClockButton" })
            {
                var tray = Native.FindWindowEx(bar, IntPtr.Zero, cls, null);
                if (tray == IntPtr.Zero || !Native.IsWindowVisible(tray)) continue;
                var r = Native.WindowRect(tray);
                return vertical ? r.Top : r.Left;
            }
            if (vertical) return barRect.Bottom - (int)(48 * Scale);

            // Windows 11 secondary taskbars draw their clock without a window, so ask UI Automation where it is.
            // Never on the UI thread: it shares an input queue with Explorer and must not block.
            if (!measuring && DateTime.UtcNow - measuredAt > ClockCheckInterval)
            {
                measuring = true;
                measuredAt = DateTime.UtcNow;
                var fallback = (int)(110 * Scale);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { clockOffset = MeasureClock(barRect, fallback); }
                    catch (Exception) { if (clockOffset < 0) clockOffset = fallback; }
                    measuring = false;
                });
            }
            return clockOffset < 0 ? (int?)null : barRect.Right - clockOffset;
        }

        int MeasureClock(Rectangle barRect, int fallback)
        {
            var items = new List<Rectangle>();
            var found = AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"));
            foreach (AutomationElement e in found)
            {
                var r = e.Current.BoundingRectangle;
                if (!r.IsEmpty) items.Add(Rectangle.FromLTRB((int)r.Left, (int)r.Top, (int)r.Right, (int)r.Bottom));
            }
            return Layout.ClockOffset(barRect, items, fallback);
        }

        void Place(Rectangle barRect, int trayStart)
        {
            var length = (int)Math.Round((vertical ? Draw.VerticalLength : Draw.WidgetWidth(state.Settings)) * Scale);
            var barLength = vertical ? barRect.Height : barRect.Width;

            var others = new List<Rectangle>();
            var covered = false;
            var seenSelf = false;
            for (var h = Native.GetWindow(bar, Native.GW_CHILD); h != IntPtr.Zero; h = Native.GetWindow(h, Native.GW_HWNDNEXT))
            {
                if (h == Handle) { seenSelf = true; continue; }
                if (!Native.IsWindowVisible(h)) continue;
                var r = Native.WindowRect(h);
                if (vertical) r = new Rectangle(r.Top, r.Left, r.Height, r.Width); // work along the taskbar
                if (IsShellWindow(Native.ClassName(h)) || r.Width > barLength / 2) { if (!seenSelf) covered = true; }
                else if (r.Width > 0) others.Add(r);
            }

            var start = Layout.Left(trayStart, length, (int)Math.Round(3 * Scale), others);
            var target = vertical ? new Rectangle(barRect.Left, start, barRect.Width, length) : new Rectangle(start, barRect.Top, length, barRect.Height);
            if (target == Bounds && target == Native.WindowRect(Handle) && !covered) return;

            var p = new Native.POINT { X = target.X, Y = target.Y };
            Native.ScreenToClient(bar, ref p);
            Native.SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, target.Width, target.Height, Native.SWP_NOACTIVATE);
            Bounds = target;
        }

        static bool IsShellWindow(string cls)
        {
            return cls.StartsWith("Windows.UI.") || cls == "Start" || cls == "TrayDummySearchControl" || cls == "TrayNotifyWnd" || cls == "ReBarWindow32" || cls == "WorkerW" || cls == "ClockButton";
        }

        void Paint()
        {
            if (Handle == IntPtr.Zero || state == null || Bounds.Width <= 0 || Bounds.Height <= 0) return;
            // Nothing on the widget changes faster than once a minute, so skip identical frames.
            var fetched = state.Usage == null ? 0 : state.Usage.FetchedAt.Ticks;
            var key = string.Join("|", Bounds.Size, Scale, hover, state.BarTheme.Text, state.SettingsVersion, state.Stale, fetched, Minutes(true), Minutes(false));
            if (key == drawn) return;
            using (var bmp = Draw.Widget(state, hover, Bounds.Width, Bounds.Height, Scale))
                if (Native.SetLayeredBitmap(Handle, bmp)) drawn = key;
        }

        long Minutes(bool session)
        {
            var l = state.Usage == null ? null : session ? state.Usage.Session : state.Usage.Weekly;
            return l == null || !l.ResetsAt.HasValue ? 0 : (long)Math.Floor((l.ResetsAt.Value - state.UtcNow).TotalMinutes);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0200: // WM_MOUSEMOVE
                    if (!hover)
                    {
                        hover = true;
                        var e = new Native.TRACKMOUSEEVENT { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)), Flags = 2, Hwnd = Handle };
                        Native.TrackMouseEvent(ref e);
                        Paint();
                    }
                    break;
                case 0x02A3: hover = false; Paint(); break;                      // WM_MOUSELEAVE
                case 0x0021: m.Result = (IntPtr)3; return;                       // WM_MOUSEACTIVATE: MA_NOACTIVATE
                case 0x0202: if (Clicked != null) Clicked(); return;             // WM_LBUTTONUP
                case 0x0205: if (RightClicked != null) RightClicked(); return;   // WM_RBUTTONUP
            }
            base.WndProc(ref m);
        }
    }
}

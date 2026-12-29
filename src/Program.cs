using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClaudeLimit
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "--enable-startup") >= 0) Startup.Set(true);

            bool first;
            using (var mutex = new Mutex(true, @"Local\ClaudeLimitWidget", out first))
            {
                if (!first) return;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log(e.ExceptionObject);
                Startup.RepairPath();
                using (new Controller()) Application.Run();
                GC.KeepAlive(mutex);
            }
        }

        static void Log(object error)
        {
            try
            {
                Directory.CreateDirectory(UsageClient.DataDir);
                File.WriteAllText(Path.Combine(UsageClient.DataDir, "error.log"), DateTime.Now + Environment.NewLine + error);
            }
            catch (Exception) { }
        }
    }

    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "ClaudeLimitWidget";
        static string Command { get { return "\"" + Application.ExecutablePath + "\""; } }

        public static bool Enabled
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
        }

        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue(Name, Command); else k.DeleteValue(Name, false);
        }

        /// <summary>Keeps auto-start working after the exe is moved.</summary>
        public static void RepairPath() { if (Enabled) Set(true); }
    }

    /// <summary>Owns the data, the refresh schedule, one widget per taskbar and the shared panel.</summary>
    class Controller : IDisposable
    {
        readonly Form ui = new Form { ShowInTaskbar = false }; // never shown: marshals results to the UI thread, owns the menu's focus
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1000 };
        readonly ViewState state = new ViewState();
        readonly Dictionary<IntPtr, TaskbarWidget> widgets = new Dictionary<IntPtr, TaskbarWidget>(); // by taskbar
        readonly PanelForm panel;
        ContextMenuStrip menu;
        DateTime nextFetch = DateTime.MinValue;
        DateTime lastFetch = DateTime.MinValue;

        public Controller()
        {
            var force = ui.Handle;
            state.Settings = Settings.Load();
            L.Use(state.Settings.Language);
            state.Usage = UsageClient.LoadCache();
            panel = new PanelForm(state, new PanelActions { Refresh = () => Fetch(true), Change = Change, ToggleStartup = ToggleStartup });
            timer.Tick += (s, e) => Tick();
            timer.Start();
            Tick();
        }

        void Tick()
        {
            state.UtcNow = DateTime.UtcNow;
            state.ApplyThemes(LightTaskbar());
            state.StartsWithWindows = Startup.Enabled;
            if (state.UtcNow >= nextFetch) Fetch(false);
            SyncTaskbars();
            Render();
        }

        void Change(Action<Settings> edit)
        {
            edit(state.Settings);
            state.Settings.Save();
            state.SettingsVersion++;
            L.Use(state.Settings.Language);
            if (state.Status == FetchStatus.Ok) nextFetch = lastFetch.AddMinutes(state.Settings.RefreshMinutes);
            Tick();
        }

        void ToggleStartup()
        {
            Startup.Set(!Startup.Enabled);
            Tick();
        }

        /// <summary>Follows monitors being plugged in or out and Explorer restarts.</summary>
        void SyncTaskbars()
        {
            var bars = Native.Taskbars(state.Settings.AllMonitors);
            foreach (var bar in new List<IntPtr>(widgets.Keys))
                if (!bars.Contains(bar))
                {
                    widgets[bar].DestroyHandle();
                    widgets.Remove(bar);
                }
            foreach (var bar in bars)
            {
                if (widgets.ContainsKey(bar)) continue;
                var widget = new TaskbarWidget(bar);
                widget.Clicked += () => panel.Toggle(widget);
                widget.RightClicked += () => ShowMenu(widget);
                widgets.Add(bar, widget);
            }
        }

        void Render()
        {
            foreach (var w in widgets.Values) w.Update(state);
            if (panel.Visible) panel.Invalidate();
        }

        static bool LightTaskbar()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return k != null && Equals(k.GetValue("SystemUsesLightTheme"), 1);
        }

        void Fetch(bool manual)
        {
            var now = DateTime.UtcNow;
            // Manual refreshes respect a server back-off and are limited to one per 5 seconds.
            if (state.Busy || manual && (now - lastFetch < TimeSpan.FromSeconds(5) || state.Status == FetchStatus.RateLimited && now < nextFetch)) return;
            state.Busy = true;
            lastFetch = now;
            Render();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                FetchResult result;
                try { result = UsageClient.Fetch(); }
                catch (Exception) { result = new FetchResult { Status = FetchStatus.Offline }; }
                try { ui.BeginInvoke((Action)(() => Done(result))); }
                catch (InvalidOperationException) { } // shutting down
            });
        }

        void Done(FetchResult r)
        {
            var now = DateTime.UtcNow;
            state.Busy = false;
            state.Status = r.Status;
            state.UtcNow = now;
            if (r.Plan != null) state.Plan = r.Plan;
            if (r.Usage != null) state.Usage = r.Usage;

            switch (r.Status)
            {
                case FetchStatus.Ok:
                    nextFetch = now.AddMinutes(state.Settings.RefreshMinutes);
                    // Pick up a rollover right after it happens.
                    foreach (var l in new[] { r.Usage.Session, r.Usage.Weekly })
                        if (l != null && l.ResetsAt.HasValue && l.ResetsAt.Value > now && l.ResetsAt.Value.AddSeconds(5) < nextFetch)
                            nextFetch = l.ResetsAt.Value.AddSeconds(5);
                    break;
                case FetchStatus.RateLimited: nextFetch = now + (r.RetryAfter ?? TimeSpan.FromMinutes(5)); break;
                default: nextFetch = now + TimeSpan.FromSeconds(30); break;
            }
            Render();
        }

        void ShowMenu(TaskbarWidget widget)
        {
            if (menu != null) menu.Dispose();
            var t = state.PanelTheme;
            menu = new ContextMenuStrip { Renderer = new MenuRenderer(t), ShowImageMargin = false, Font = new Font("Segoe UI", 12 * widget.Scale, GraphicsUnit.Pixel), ForeColor = t.Text, BackColor = t.Surface };
            menu.Items.Add(L.T("Yenile", "Refresh"), null, (s, e) => Fetch(true));
            menu.Items.Add(L.T("Ayarlar", "Settings"), null, (s, e) => panel.Open(widget, true));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("Çıkış", "Quit"), null, (s, e) => Application.Exit());
            foreach (ToolStripItem i in menu.Items) { i.ForeColor = t.Text; i.Padding = new Padding(0, 4, 0, 4); }
            var round = 2;
            Native.DwmSetWindowAttribute(menu.Handle, 33, ref round, 4);
            Native.SetForegroundWindow(ui.Handle); // so that clicking elsewhere closes the menu
            var b = widget.Bounds;
            var screen = Screen.FromRectangle(b).Bounds;
            if (b.Height > b.Width) menu.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);
            else if (b.Top > screen.Top + screen.Height / 2) menu.Show(new Point(Cursor.Position.X, b.Top - 4), ToolStripDropDownDirection.AboveRight);
            else menu.Show(new Point(Cursor.Position.X, b.Bottom + 4), ToolStripDropDownDirection.BelowRight);
        }

        public void Dispose()
        {
            timer.Dispose();
            if (menu != null) menu.Dispose();
            panel.Dispose();
            foreach (var w in widgets.Values) w.DestroyHandle();
            ui.Dispose();
        }
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme theme;
        public MenuRenderer(Theme t) { theme = t; RoundedEdges = false; }

        static void Fill(Graphics g, Color c, Rectangle r) { using (var b = new SolidBrush(c)) g.FillRectangle(b, r); }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { Fill(e.Graphics, theme.Surface, e.AffectedBounds); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected) Fill(e.Graphics, theme.Track, new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2));
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { Fill(e.Graphics, theme.Line, new Rectangle(8, e.Item.Height / 2, e.Item.Width - 16, 1)); }
    }
}

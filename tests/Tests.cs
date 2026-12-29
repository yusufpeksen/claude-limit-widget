using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace ClaudeLimit
{
    static class Tests
    {
        static int failed;

        static void Eq(object expected, object actual, string name)
        {
            if (Equals(expected, actual)) { Console.WriteLine("ok    " + name); return; }
            failed++;
            Console.WriteLine("FAIL  " + name + ": expected <" + expected + "> got <" + actual + ">");
        }

        static TaskbarItem Item(string id, int left, int width) { return new TaskbarItem { Id = id, Area = new Rectangle(left, 1032, width, 48) }; }

        static bool Throws(string json)
        {
            try { Usage.Parse(json, DateTime.UtcNow); return false; } catch (Exception) { return true; }
        }

        static string Sample(int session, int weekly)
        {
            return "{\"five_hour\":{\"utilization\":" + session + ".0,\"resets_at\":\"2026-12-29T22:00:00+00:00\"}," +
                "\"seven_day\":{\"utilization\":" + weekly + ".0,\"resets_at\":\"2027-01-03T15:00:00+00:00\"},\"seven_day_opus\":null," +
                "\"limits\":[{\"kind\":\"session\",\"percent\":3,\"scope\":null},{\"kind\":\"weekly_scoped\",\"percent\":42,\"resets_at\":\"2027-01-03T15:00:00+00:00\",\"scope\":{\"model\":{\"display_name\":\"Opus\"}}}]," +
                "\"meter\":{\"warning\":70.0,\"critical\":95.0}," +
                "\"seven_day_breakdown\":{\"rows\":[{\"display_name\":\"Claude Code\",\"percent_of_limit\":10},{\"display_name\":\"Cowork\",\"percent_of_limit\":0}]}}";
        }

        [STAThread]
        static int Main(string[] args)
        {
            var now = new DateTime(2026, 12, 29, 19, 50, 0, DateTimeKind.Utc);
            var u = Usage.Parse(Sample(3, 11), now);
            Eq(3.0, u.Session.Percent, "session percent");
            Eq(11.0, u.Weekly.Percent, "weekly percent");
            Eq(new DateTime(2026, 12, 29, 22, 0, 0), u.Session.ResetsAt.Value, "reset time is UTC");
            Eq(1, u.Scoped.Count, "scoped limits");
            Eq("Opus", u.Scoped[0].Name, "scoped name");
            Eq(1, u.Breakdown.Count, "zero shares hidden");
            Eq(70.0, u.Warning, "warning threshold from server");
            Eq(0.0, u.Session.PercentAt(now.AddHours(3)), "rolled-over window reads 0");

            var idle = Usage.Parse("{\"five_hour\":{\"utilization\":0,\"resets_at\":null},\"seven_day\":null}", now);
            Eq(false, idle.Session.ResetsAt.HasValue, "null reset time");
            Eq(null, idle.Weekly, "missing weekly");
            Eq(75.0, idle.Warning, "default threshold");
            Eq(true, Throws("{}"), "empty response rejected");
            Eq(true, Throws("<html>"), "non-JSON rejected");

            Eq("4g 19s", Format.Remaining(new TimeSpan(4, 19, 10, 0)), "days");
            Eq("2s 10dk", Format.Remaining(new TimeSpan(2, 10, 0)), "hours");
            Eq("9dk", Format.Remaining(new TimeSpan(0, 9, 59)), "minutes");
            Eq("<1dk", Format.Remaining(TimeSpan.FromSeconds(20)), "under a minute");
            var local = new DateTime(2026, 12, 29, 22, 50, 0);
            Eq("bugün 23:00", Format.Clock(local.AddMinutes(10), local), "today");
            Eq("yarın 01:00", Format.Clock(new DateTime(2026, 12, 30, 1, 0, 0), local), "tomorrow");
            Eq("Pazar 18:00", Format.Clock(new DateTime(2027, 1, 3, 18, 0, 0), local), "weekday");

            Eq(1951, Layout.Left(2204, 250, 3, new Rectangle[0]), "next to tray");
            Eq(1718, Layout.Left(2204, 250, 3, new[] { new Rectangle(1971, 0, 230, 60) }), "left of another widget");
            Eq(1951, Layout.Left(2204, 250, 3, new[] { new Rectangle(100, 0, 230, 60) }), "distant window ignored");
            Eq(1615, Layout.Left(2204, 250, 3, new[] { new Rectangle(1868, 0, 100, 60), new Rectangle(1971, 0, 230, 60) }), "two widgets, any order");

            var second = new Rectangle(2560, 1032, 1920, 48);
            var m = Layout.Measure(second, new[] {
                Item("StartButton", 2560, 55), Item("app", 3455, 44), Item("SystemTrayIcon", 4448, 24), Item("SystemTrayIcon", 4379, 65), Item("off-screen", 0, 0) }, 110);
            Eq(101, m.ClockOffset, "secondary clock offset");
            Eq(3499, m.ButtonsEnd(4379), "end of app buttons");
            Eq(false, m.Weather.HasValue, "no weather button");
            Eq(110, Layout.Measure(second, new TaskbarItem[0], 110).ClockOffset, "secondary clock fallback");
            Eq(3983, Layout.Left(second.Right - m.ClockOffset, 204, 3, new[] { new Rectangle(4190, 1032, 187, 48) }), "secondary: left of another widget");
            m = Layout.Measure(second, new[] { Item("WidgetsButton", 4200, 160), Item("app", 3455, 44) }, 110);
            Eq(4200, m.Weather.Value.Left, "weather button next to the clock");
            Eq(3499, m.ButtonsEnd(4379), "weather button is not an app button");
            Eq(false, Layout.Measure(second, new[] { Item("WidgetsButton", 2560, 160) }, 110).Weather.HasValue, "weather button on the left");

            var widths = string.Join(" ", Draw.Variants(new Settings()).ConvertAll(o => Draw.WidgetWidth(o).ToString()).ToArray());
            Eq("204 153 130 68", widths, "layouts shrink");
            Eq(1, Draw.Variants(new Settings { Style = "text", ShowLogo = false, ShowCountdown = false }).Count, "smallest layout has no smaller one");


            var screen = new Rectangle(0, 0, 1920, 1080);
            var card = new Size(320, 400);
            Eq(new Rectangle(1480, 628, 320, 400), Layout.Panel(screen, new Rectangle(1600, 1040, 200, 40), card, 12), "panel above a bottom taskbar");
            Eq(new Rectangle(1480, 52, 320, 400), Layout.Panel(screen, new Rectangle(1600, 0, 200, 40), card, 12), "panel below a top taskbar");
            Eq(new Rectangle(74, 550, 320, 400), Layout.Panel(screen, new Rectangle(0, 850, 62, 100), card, 12), "panel right of a left taskbar");
            Eq(new Rectangle(1526, 550, 320, 400), Layout.Panel(screen, new Rectangle(1858, 850, 62, 100), card, 12), "panel left of a right taskbar");
            Eq(new Point(74, 12), Layout.Panel(screen, new Rectangle(0, 850, 62, 100), new Size(320, 1200), 12).Location, "tall panel stays on screen");

            L.Use("en");
            Eq("5%", Format.Percent(5), "English percent");
            Eq("4d 19h", Format.Remaining(new TimeSpan(4, 19, 10, 0)), "English duration");
            Eq("Sunday 18:00", Format.Clock(new DateTime(2027, 1, 3, 18, 0, 0), local), "English weekday");
            L.Use("tr");

            var s = new Settings { Palette = "ocean", Style = "rings", RefreshMinutes = 10, ShowLogo = false, Custom = Color.FromArgb(1, 2, 3) };
            Eq(s.ToJson(), Settings.Parse(s.ToJson()).ToJson(), "settings round trip");
            Eq("#010203", s.CustomColor, "custom colour as hex");
            var defaults = new Settings().ToJson();
            Eq(defaults, Settings.Parse("not json").ToJson(), "damaged settings");
            Eq(defaults, Settings.Parse("{\"RefreshMinutes\":\"x\"}").ToJson(), "wrong type in settings");
            Eq(defaults, Settings.Parse("{\"Palette\":\"x\",\"CustomColor\":\"red\",\"Style\":null,\"Appearance\":\"\",\"Language\":\"xx\",\"RefreshMinutes\":0,\"Extra\":1}").ToJson(), "invalid values in settings");
            Eq(204, Draw.WidgetWidth(new Settings()), "default width");

            var view = new ViewState();
            Eq(30.0, view.Shown(30), "shows used");
            view.Settings.ShowRemaining = true;
            Eq(70.0, view.Shown(30), "shows remaining");
            foreach (var light in new[] { false, true })
            {
                foreach (var p in Palette.All)
                {
                    var th = Theme.Create(light, new Settings { Palette = p.Id });
                    Eq(true, Theme.Contrast(th.Accent, th.Surface) >= 3, p.Id + (light ? " light" : " dark") + " accent is visible");
                }
                foreach (var hex in new[] { "#000000", "#FFFFFF", "#202020", "#FFFF00" })
                {
                    var th = Theme.Create(light, new Settings { Palette = "custom", CustomColor = hex });
                    Eq(true, Theme.Contrast(th.Accent, th.Surface) >= 2.5, "custom " + hex + (light ? " light" : " dark") + " is visible");
                }
            }

            PanelFlow(now);

            if (args.Length > 0) Previews(args[0], now);
            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed;
        }

        static object Call(object o, string method, params object[] args)
        {
            return o.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, args);
        }

        /// <summary>Clicks through the panel without showing a window.</summary>
        static void PanelFlow(DateTime now)
        {
            var v = View(now, 3, 11, false, new Settings());
            int refreshed = 0, startup = 0;
            var actions = new PanelActions { Refresh = () => refreshed++, ToggleStartup = () => startup++, Change = edit => { edit(v.Settings); v.ApplyThemes(false); } };
            using (var panel = new PanelForm(v, actions))
            using (var bmp = new Bitmap(320, 640))
            {
                panel.Size = bmp.Size;
                var hitsField = typeof(PanelForm).GetField("hits", BindingFlags.Instance | BindingFlags.NonPublic);
                Func<System.Collections.Generic.List<Hit>> paint = () =>
                {
                    panel.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                    return (System.Collections.Generic.List<Hit>)hitsField.GetValue(panel);
                };
                Action<int> click = i =>
                {
                    var a = paint()[i].Area;
                    Call(panel, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, (int)(a.X + a.Width / 2), (int)(a.Y + a.Height / 2), 0));
                };
                Action<Keys> press = k => { paint(); Call(panel, "ProcessCmdKey", new Message(), k); };

                Eq(2, paint().Count, "limits page has two buttons");
                click(0);
                Eq(1, refreshed, "refresh button");
                click(1);
                Eq(26, paint().Count, "settings page controls");
                click(2); Eq("ocean", v.Settings.Palette, "click theme");
                click(9); Eq("rings", v.Settings.Style, "click style");
                click(13); Eq("light", v.Settings.Appearance, "click panel appearance");
                click(15); Eq(true, v.Settings.ShowRemaining, "click percent mode");
                click(18); Eq(10, v.Settings.RefreshMinutes, "click interval");
                click(21); Eq("en", v.Settings.Language, "click language");
                click(22); Eq(false, v.Settings.ShowLogo, "click logo switch");
                click(23); Eq(false, v.Settings.ShowCountdown, "click countdown switch");
                click(24); Eq(false, v.Settings.AllMonitors, "click monitors switch");
                click(25); Eq(1, startup, "click startup switch");
                press(Keys.Tab); press(Keys.Tab); press(Keys.Space);
                Eq("claude", v.Settings.Palette, "keyboard selects a theme");
                press(Keys.Escape);
                Eq(2, paint().Count, "Escape goes back");
            }
        }

        /// <summary>Renders sample data only, so the image is safe to publish.</summary>
        static void Previews(string path, DateTime now)
        {
            L.Use("en");
            const float s = 1.5f;
            const int cell = 510;
            var pages = new[]
            {
                View(now, 34, 58, false, new Settings()),
                View(now, 78, 41, false, new Settings { Palette = "ocean", Style = "rings" }),
                View(now, 22, 93, true, new Settings { Palette = "violet", Style = "text" }),
                View(now, 47, 12, false, new Settings { Palette = "forest", ShowRemaining = true, ShowLogo = false })
            };
            using (var sheet = new Bitmap(cell * pages.Length + 30, 960))
            using (var g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(70, 74, 82));
                for (var i = 0; i < pages.Length; i++)
                {
                    var v = pages[i];
                    var left = 30 + cell * i;
                    using (var b = new SolidBrush(v.BarTheme.Text.R > 128 ? Color.FromArgb(28, 28, 28) : Color.FromArgb(238, 238, 238)))
                        g.FillRectangle(b, left, 24, 480, 72);
                    using (var w = Draw.Widget(v, v.Settings, false, (int)(Draw.WidgetWidth(v.Settings) * s), 72, s)) g.DrawImageUnscaled(w, left + 8, 24);
                    using (var p = new Bitmap(480, 960))
                    using (var pg = Graphics.FromImage(p))
                    {
                        pg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        pg.ScaleTransform(s, s);
                        var ui = new Ui { G = pg, T = v.PanelTheme };
                        var h = (int)(s * (i % 2 == 0 ? Draw.LimitsPage(ui, v, new PanelActions()) : Draw.SettingsPage(ui, v, new PanelActions())));
                        g.DrawImage(p, new Rectangle(left, 116, 480, h), new Rectangle(0, 0, 480, h), GraphicsUnit.Pixel);
                    }
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }

        static ViewState View(DateTime now, int session, int weekly, bool light, Settings settings)
        {
            var v = new ViewState { Usage = Usage.Parse(Sample(session, weekly), now), Status = FetchStatus.Ok, Plan = "pro", UtcNow = now, Settings = settings, StartsWithWindows = true };
            v.ApplyThemes(light);
            return v;
        }
    }
}

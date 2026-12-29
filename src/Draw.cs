using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ClaudeLimit
{
    /// <summary>Everything the widget and the panel need to draw one frame.</summary>
    public class ViewState
    {
        public Usage Usage;
        public string Plan;
        public FetchStatus? Status; // null until the first request finishes
        public bool Busy;
        public DateTime UtcNow;
        public Settings Settings = new Settings();
        public int SettingsVersion;
        public bool StartsWithWindows;
        public Theme BarTheme;   // matches the taskbar
        public Theme PanelTheme; // follows the user's choice

        public bool Stale
        {
            get { return Usage != null && (Status == FetchStatus.TokenExpired || Status == FetchStatus.NoCredentials || UtcNow - Usage.FetchedAt > TimeSpan.FromMinutes(Settings.RefreshMinutes + 8)); }
        }

        public void ApplyThemes(bool lightTaskbar)
        {
            BarTheme = Theme.Create(lightTaskbar, Settings);
            PanelTheme = Theme.Create(Settings.Appearance == "auto" ? lightTaskbar : Settings.Appearance == "light", Settings);
        }

        /// <summary>The percentage to display: used, or left if the user prefers that.</summary>
        public double Shown(double used) { return Settings.ShowRemaining ? Math.Max(0, 100 - used) : used; }
    }

    /// <summary>Drawing primitives. All coordinates are 96-dpi pixels.</summary>
    public static partial class Draw
    {
        public const float AlignLeft = 0, AlignCenter = 0.5f, AlignRight = 1;
        const string Regular = "Segoe UI", Semibold = "Segoe UI Semibold";

        static readonly StringFormat Tight = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };

        public static void Text(Graphics g, string s, string family, float px, Color c, float x, float centerY, float align = AlignLeft)
        {
            using (var f = new Font(family, px, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(c))
            {
                var size = g.MeasureString(s, f, PointF.Empty, Tight);
                g.DrawString(s, f, b, x - size.Width * align, centerY - size.Height / 2, Tight);
            }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            using (var p = Round(r, radius))
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void Bar(Graphics g, RectangleF r, double percent, Color track, Color fill)
        {
            Fill(g, r, r.Height / 2, track);
            if (percent <= 0) return;
            var w = Math.Max(r.Height, r.Width * (float)Math.Min(percent, 100) / 100);
            Fill(g, new RectangleF(r.X, r.Y, w, r.Height), r.Height / 2, fill);
        }

        static void Ring(Graphics g, float cx, float cy, float radius, double percent, Color track, Color fill)
        {
            var r = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
            using (var pen = new Pen(track, 3)) g.DrawEllipse(pen, r);
            if (percent <= 0) return;
            using (var pen = new Pen(fill, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, r, -90, Math.Max(1, 360 * (float)Math.Min(percent, 100) / 100));
        }

        static void Spark(Graphics g, float cx, float cy, float radius, Color c)
        {
            using (var pen = new Pen(c, radius * 0.24f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                for (var i = 0; i < 8; i++)
                {
                    var a = Math.PI * i / 4;
                    float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a), inner = radius * 0.3f, outer = i % 2 == 0 ? radius : radius * 0.8f;
                    g.DrawLine(pen, cx + dx * inner, cy + dy * inner, cx + dx * outer, cy + dy * outer);
                }
        }
    }

    /// <summary>The taskbar widget itself, in three styles.</summary>
    public static partial class Draw
    {
        static float ContentLeft(Settings s) { return s.ShowLogo ? 33 : 10; }
        static float RingItem(Settings s) { return s.ShowCountdown ? 80 : 64; }

        public static int WidgetWidth(Settings s)
        {
            var x = ContentLeft(s);
            switch (s.Style)
            {
                case "rings": return (int)(x + 2 * RingItem(s) + 4);
                case "text": return (int)(x + (s.ShowCountdown ? 102 : 50) + 8);
                default: return (int)(x + (s.ShowCountdown ? 163 : 112) + 8);
            }
        }

        /// <summary>The user's layout followed by ever smaller ones, for crowded taskbars.</summary>
        public static List<Settings> Variants(Settings s)
        {
            var list = new List<Settings> { s };
            Action<Action<Settings>> add = edit =>
            {
                var smaller = list[list.Count - 1].Clone();
                edit(smaller);
                if (WidgetWidth(smaller) < WidgetWidth(list[list.Count - 1])) list.Add(smaller);
            };
            add(o => o.ShowCountdown = false);
            add(o => o.ShowLogo = false);
            add(o => o.Style = "text");
            return list;
        }

        /// <summary>Height of the compact layout used on left and right taskbars.</summary>
        public const int VerticalLength = 100;

        static Color Fade(Color c, bool fade) { return fade ? Color.FromArgb(c.A * 45 / 100, c) : c; }

        public static Bitmap Widget(ViewState v, Settings layout, bool hover, int widthPx, int heightPx, float scale)
        {
            var bmp = new Bitmap(widthPx, heightPx, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                // Fully transparent pixels let clicks through, so keep an invisible 1/255 floor.
                g.Clear(Color.FromArgb(1, v.BarTheme.Text));

                float w = widthPx / scale, h = heightPx / scale;
                g.ScaleTransform(scale, scale);
                if (hover) Fill(g, new RectangleF(0, 4, w, h - 8), 4, v.BarTheme.Hover);

                var session = v.Usage == null ? null : v.Usage.Session;
                var weekly = v.Usage == null ? null : v.Usage.Weekly;
                string five = L.T("5s", "5h"), seven = L.T("7g", "7d");
                if (h > w)
                {
                    VerticalCell(g, v, five, session, w / 2, 18);
                    VerticalCell(g, v, seven, weekly, w / 2, 66);
                    return bmp;
                }
                if (layout.ShowLogo) Spark(g, 16, h / 2, 8, Fade(v.BarTheme.Accent, v.Stale || v.Usage == null));
                var x = ContentLeft(layout);
                var line = Math.Min(8.5f, h * 0.235f); // small taskbars are only 30 pixels high
                if (layout.Style == "rings")
                {
                    RingCell(g, v, layout, five, session, x, h / 2, line);
                    RingCell(g, v, layout, seven, weekly, x + RingItem(layout), h / 2, line);
                }
                else
                {
                    Row(g, v, layout, five, session, x, h / 2 - line);
                    Row(g, v, layout, seven, weekly, x, h / 2 + line);
                }
            }
            return bmp;
        }

        static void Row(Graphics g, ViewState v, Settings layout, string label, Limit limit, float x, float cy)
        {
            var t = v.BarTheme;
            var fade = v.Stale || v.Usage == null;
            var used = limit == null ? 0 : limit.PercentAt(v.UtcNow);
            var color = t.ForPercent(used, v.Usage);
            var bars = layout.Style == "bars";

            Text(g, label, Regular, 11, Fade(t.Muted, fade), x, cy);
            if (bars) Bar(g, new RectangleF(x + 18, cy - 2, 58, 4), limit == null ? 0 : v.Shown(used), Fade(t.Track, fade), Fade(color, fade));
            Text(g, limit == null ? "–" : Format.Percent(v.Shown(used)), Semibold, 12, Fade(color == t.Accent && bars ? t.Text : color, fade), x + (bars ? 112 : 50), cy, AlignRight);
            if (layout.ShowCountdown)
                Text(g, Countdown(limit, v.UtcNow), Regular, 11, Fade(t.Muted, fade), x + (bars ? 163 : 102), cy, AlignRight);
        }

        static void RingCell(Graphics g, ViewState v, Settings layout, string label, Limit limit, float x, float cy, float line)
        {
            var t = v.BarTheme;
            var fade = v.Stale || v.Usage == null;
            var used = limit == null ? 0 : limit.PercentAt(v.UtcNow);
            var color = t.ForPercent(used, v.Usage);

            Ring(g, x + 13, cy, 11.5f, limit == null ? 0 : v.Shown(used), Fade(t.Track, fade), Fade(color, fade));
            Text(g, label, Regular, 9.5f, Fade(t.Muted, fade), x + 13, cy, AlignCenter);
            Text(g, limit == null ? "–" : Format.Percent(v.Shown(used)), Semibold, 12, Fade(color == t.Accent ? t.Text : color, fade), x + 31, layout.ShowCountdown ? cy - line + 1 : cy);
            if (layout.ShowCountdown) Text(g, Countdown(limit, v.UtcNow), Regular, 10.5f, Fade(t.Muted, fade), x + 31, cy + line);
        }

        static void VerticalCell(Graphics g, ViewState v, string label, Limit limit, float cx, float cy)
        {
            var t = v.BarTheme;
            var fade = v.Stale || v.Usage == null;
            var used = limit == null ? 0 : limit.PercentAt(v.UtcNow);
            var color = t.ForPercent(used, v.Usage);

            Ring(g, cx, cy, 11.5f, limit == null ? 0 : v.Shown(used), Fade(t.Track, fade), Fade(color, fade));
            Text(g, label, Regular, 9.5f, Fade(t.Muted, fade), cx, cy, AlignCenter);
            Text(g, limit == null ? "–" : Format.Percent(v.Shown(used)), Semibold, 12, Fade(color == t.Accent ? t.Text : color, fade), cx, cy + 22, AlignCenter);
        }

        static string Countdown(Limit limit, DateTime utcNow)
        {
            if (limit == null || !limit.ResetsAt.HasValue || limit.HasReset(utcNow)) return "–";
            return Format.Remaining(limit.ResetsAt.Value - utcNow);
        }
    }

    public static class Layout
    {
        /// <summary>
        /// Left edge for the widget: directly left of the tray, stepping over any other
        /// program's window that is already embedded there.
        /// </summary>
        public static int Left(int trayLeft, int width, int gap, IEnumerable<Rectangle> others)
        {
            var list = new List<Rectangle>(others);
            list.Sort((a, b) => b.Right.CompareTo(a.Right));
            var right = trayLeft - gap;
            foreach (var o in list)
                if (o.Left < right && o.Right > right - width) right = o.Left - gap;
            return right - width;
        }

        /// <summary>Where the panel opens: beside the widget, on the screen side of the taskbar.</summary>
        public static Rectangle Panel(Rectangle screen, Rectangle widget, Size size, int margin)
        {
            int x, y;
            if (widget.Height > widget.Width)
            {
                x = widget.Left < screen.Left + screen.Width / 2 ? widget.Right + margin : widget.Left - size.Width - margin;
                y = widget.Bottom - size.Height;
            }
            else
            {
                x = widget.Right - size.Width;
                y = widget.Top > screen.Top + screen.Height / 2 ? widget.Top - size.Height - margin : widget.Bottom + margin;
            }
            x = Math.Max(screen.Left + margin, Math.Min(x, screen.Right - size.Width - margin));
            y = Math.Max(screen.Top + margin, Math.Min(y, screen.Bottom - size.Height - margin));
            return new Rectangle(new Point(x, y), size);
        }

        /// <summary>Sorts a taskbar's buttons into the clock area, the weather button and everything else.</summary>
        public static Measured Measure(Rectangle bar, IEnumerable<TaskbarItem> items, int fallbackClock)
        {
            var clock = int.MaxValue;
            var buttons = new List<Rectangle>();
            Rectangle? weather = null;
            foreach (var i in items)
            {
                var r = i.Area;
                if (r.Width <= 0 || r.Left < bar.Left || r.Right > bar.Right) continue;
                var onRight = r.Left > bar.Left + bar.Width / 2;
                if (i.Id == "SystemTrayIcon") { if (onRight) clock = Math.Min(clock, r.Left); }
                else if (i.Id == "WidgetsButton" && onRight) weather = r;
                else buttons.Add(r);
            }
            return new Measured { ClockOffset = clock == int.MaxValue ? fallbackClock : bar.Right - clock, Weather = weather, Buttons = buttons };
        }
    }

    public struct TaskbarItem
    {
        public string Id;
        public Rectangle Area;
    }

    /// <summary>What UI Automation knows about a taskbar that has no window of its own.</summary>
    public class Measured
    {
        public int ClockOffset; // from the taskbar's right edge
        public Rectangle? Weather;
        public List<Rectangle> Buttons = new List<Rectangle>();

        /// <summary>Right edge of the last app button before the tray.</summary>
        public int ButtonsEnd(int trayStart)
        {
            var end = int.MinValue;
            foreach (var b in Buttons) if (b.Right <= trayStart) end = Math.Max(end, b.Right);
            return end;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ClaudeLimit
{
    public class Hit
    {
        public RectangleF Area;
        public Action Run;
    }

    /// <summary>What the panel's buttons do. Unset actions do nothing.</summary>
    public class PanelActions
    {
        public Action Refresh, OpenSettings, Back, PickColor, ToggleStartup;
        public Action<Action<Settings>> Change = _ => { };
    }

    /// <summary>One paint pass: draws controls and records where they can be clicked.</summary>
    public class Ui
    {
        public Graphics G;
        public Theme T;
        public PointF Mouse = new PointF(-1, -1);
        public int Focus = -1; // index into Hits, set by keyboard navigation
        public readonly List<Hit> Hits = new List<Hit>();

        /// <summary>Registers a clickable area; returns whether the mouse is over it.</summary>
        public bool Click(RectangleF area, float radius, Action run)
        {
            if (Hits.Count == Focus)
                using (var p = Draw.Round(RectangleF.Inflate(area, 2, 2), radius + 2))
                using (var pen = new Pen(T.Text, 1.5f)) G.DrawPath(pen, p);
            Hits.Add(new Hit { Area = area, Run = run });
            return area.Contains(Mouse);
        }
    }

    /// <summary>The panel's two pages. Each returns its height in 96-dpi pixels.</summary>
    public static partial class Draw
    {
        public const int PanelWidth = 320;
        const float Left = 20, Right = PanelWidth - 20;

        static void Prepare(Ui ui)
        {
            ui.G.SmoothingMode = SmoothingMode.AntiAlias;
            ui.G.PixelOffsetMode = PixelOffsetMode.HighQuality;
            ui.G.Clear(ui.T.Surface);
        }

        public static float LimitsPage(Ui ui, ViewState v, PanelActions actions)
        {
            Prepare(ui);
            var g = ui.G;
            var t = ui.T;
            Spark(g, Left + 8, 30, 8, t.Accent);
            Text(g, L.T("Claude limitleri", "Claude limits"), Semibold, 15, t.Text, Left + 25, 30);
            if (!string.IsNullOrEmpty(v.Plan))
                Text(g, char.ToUpperInvariant(v.Plan[0]) + v.Plan.Substring(1), Regular, 12, t.Muted, Right, 30, AlignRight);

            float y = 58;
            var u = v.Usage;
            if (u != null)
            {
                if (u.Session != null) y = Block(g, v, L.T("5 saatlik", "5-hour"), u.Session, y);
                if (u.Weekly != null) y = Block(g, v, L.T("Haftalık", "Weekly"), u.Weekly, y);
                foreach (var s in u.Scoped) y = Block(g, v, L.T("Haftalık", "Weekly") + " · " + s.Name, s, y);

                if (u.Breakdown.Count > 0 && u.Weekly != null && !u.Weekly.HasReset(v.UtcNow))
                {
                    Rule(g, t, y);
                    y += 20;
                    Text(g, L.T("Haftalık kullanımın dağılımı", "Weekly usage by product"), Regular, 12, t.Muted, Left, y);
                    y += 22;
                    foreach (var s in u.Breakdown)
                    {
                        Text(g, s.Name, Regular, 13, t.Text, Left, y);
                        Text(g, Format.Percent(s.Percent), Regular, 13, t.Text, Right, y, AlignRight);
                        y += 22;
                    }
                    y += 2;
                }
            }

            Rule(g, t, y);
            var problem = Problem(v);
            if (problem != null)
            {
                y += 20;
                Text(g, problem, Regular, 12, t.Warning, Left, y);
                y += 4;
            }
            y += 22;
            Text(g, v.Busy ? L.T("Güncelleniyor…", "Updating…") : u == null ? L.T("Henüz veri yok", "No data yet")
                : L.T("Güncellendi: ", "Updated: ") + Format.Clock(u.FetchedAt.ToLocalTime(), v.UtcNow.ToLocalTime()), Regular, 12, t.Muted, Left, y);
            Link(ui, L.T("Yenile", "Refresh"), Right - 58, y, v.Busy ? t.Muted : t.Accent, actions.Refresh);
            Link(ui, L.T("Ayarlar", "Settings"), Right, y, t.Accent, actions.OpenSettings);
            return y + 24;
        }

        static void Link(Ui ui, string text, float right, float cy, Color c, Action run)
        {
            var area = new RectangleF(right - 50, cy - 13, 57, 26);
            if (ui.Click(area, 4, run)) Fill(ui.G, area, 4, ui.T.Track);
            Text(ui.G, text, Semibold, 12, c, area.X + area.Width / 2, cy, AlignCenter);
        }

        static void Rule(Graphics g, Theme t, float y)
        {
            using (var b = new SolidBrush(t.Line)) g.FillRectangle(b, Left, y, Right - Left, 1);
        }

        static float Block(Graphics g, ViewState v, string title, Limit limit, float y)
        {
            var t = v.PanelTheme;
            var used = limit.PercentAt(v.UtcNow);
            var color = t.ForPercent(used, v.Usage);
            Text(g, title, Regular, 13, t.Text, Left, y + 10);
            var value = Format.Percent(v.Shown(used)) + (v.Settings.ShowRemaining ? L.T(" kaldı", " left") : "");
            Text(g, value, Semibold, 20, color == t.Accent ? t.Text : color, Right, y + 8, AlignRight);
            Bar(g, new RectangleF(Left, y + 27, Right - Left, 6), v.Shown(used), t.Track, color);

            string reset;
            if (limit.HasReset(v.UtcNow)) reset = L.T("Sıfırlandı", "Reset");
            else if (!limit.ResetsAt.HasValue) reset = L.T("Henüz başlamadı", "Not started yet");
            else
            {
                var left = Format.Remaining(limit.ResetsAt.Value - v.UtcNow);
                reset = L.T("Sıfırlanma: ", "Resets ") + Format.Clock(limit.ResetsAt.Value.ToLocalTime(), v.UtcNow.ToLocalTime()) + "  ·  " + L.T(left + " sonra", "in " + left);
            }
            Text(g, reset, Regular, 12, t.Muted, Left, y + 47);
            return y + 72;
        }

        static string Problem(ViewState v)
        {
            switch (v.Status)
            {
                case FetchStatus.NoCredentials: return L.T("Claude Code girişi yok. Terminalde claude aç.", "Not signed in. Run claude in a terminal.");
                case FetchStatus.TokenExpired: return L.T("Oturum süresi doldu. Claude Code'u açıp kullan.", "Session expired. Open and use Claude Code.");
                case FetchStatus.RateLimited: return L.T("Çok sık sorgulandı. Biraz sonra denenecek.", "Too many requests. Will retry later.");
                case FetchStatus.Offline: return L.T("Anthropic'e ulaşılamadı. Tekrar denenecek.", "Can't reach Anthropic. Will retry.");
                default: return null;
            }
        }

        public static float SettingsPage(Ui ui, ViewState v, PanelActions actions)
        {
            Prepare(ui);
            var g = ui.G;
            var t = ui.T;
            var s = v.Settings;

            var back = new RectangleF(Left - 8, 16, 28, 28);
            if (ui.Click(back, 4, actions.Back)) Fill(g, back, 4, t.Track);
            using (var pen = new Pen(t.Text, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(Left + 8, 25), new PointF(Left + 3, 30), new PointF(Left + 8, 35) });
            Text(g, L.T("Ayarlar", "Settings"), Semibold, 15, t.Text, Left + 25, 30);

            var palette = Palette.Find(s.Palette);
            Text(g, L.T("Tema", "Theme"), Regular, 13, t.Text, Left, 66);
            Text(g, palette == null ? L.T("Özel renk", "Custom colour") : L.T(palette.Tr, palette.En), Regular, 12, t.Muted, Right, 66, AlignRight);
            const float size = 26;
            var step = (Right - Left - size) / Palette.All.Length;
            var x = Left;
            var lightSurface = Theme.TextOn(t.Surface) == Color.Black;
            foreach (var p in Palette.All)
            {
                var id = p.Id;
                Swatch(ui, x, 84, size, lightSurface ? p.OnLight : p.OnDark, s.Palette == id, null, () => actions.Change(o => o.Palette = id));
                x += step;
            }
            Swatch(ui, x, 84, size, s.Custom, palette == null, "+", actions.PickColor);

            float y = 122;
            Rule(g, t, y);
            y += 24;
            y = Choice(ui, y, L.T("Widget", "Widget"), Settings.Styles, new[] { L.T("Çubuk", "Bars"), L.T("Halka", "Rings"), L.T("Sade", "Text") }, s.Style, i => actions.Change(o => o.Style = i));
            y = Choice(ui, y, L.T("Panel", "Panel"), Settings.Appearances, new[] { L.T("Oto", "Auto"), L.T("Koyu", "Dark"), L.T("Açık", "Light") }, s.Appearance, i => actions.Change(o => o.Appearance = i));
            y = Choice(ui, y, L.T("Yüzde", "Percent"), new[] { false, true }, new[] { L.T("Kullanılan", "Used"), L.T("Kalan", "Left") }, s.ShowRemaining, i => actions.Change(o => o.ShowRemaining = i));
            y = Choice(ui, y, L.T("Yenileme", "Refresh"), Settings.Intervals, Array.ConvertAll(Settings.Intervals, m => m + L.T(" dk", " min")), s.RefreshMinutes, i => actions.Change(o => o.RefreshMinutes = i));
            y = Choice(ui, y, L.T("Dil", "Language"), Settings.Languages, new[] { L.T("Oto", "Auto"), "TR", "EN" }, s.Language, i => actions.Change(o => o.Language = i));

            y -= 6;
            Rule(g, t, y);
            y += 22;
            y = Switch(ui, y, L.T("Logoyu göster", "Show logo"), s.ShowLogo, () => actions.Change(o => o.ShowLogo = !o.ShowLogo));
            y = Switch(ui, y, L.T("Sıfırlanma süresini göster", "Show time until reset"), s.ShowCountdown, () => actions.Change(o => o.ShowCountdown = !o.ShowCountdown));
            y = Switch(ui, y, L.T("Tüm monitörlerde göster", "Show on all monitors"), s.AllMonitors, () => actions.Change(o => o.AllMonitors = !o.AllMonitors));
            y = Switch(ui, y, L.T("Windows ile başlat", "Start with Windows"), v.StartsWithWindows, actions.ToggleStartup);
            return y + 2;
        }

        static void Swatch(Ui ui, float x, float y, float size, Color c, bool selected, string glyph, Action run)
        {
            var r = new RectangleF(x, y, size, size);
            var over = ui.Click(r, size / 2, run);
            if (selected || over)
                using (var pen = new Pen(selected ? ui.T.Text : ui.T.Muted, selected ? 2 : 1)) ui.G.DrawEllipse(pen, RectangleF.Inflate(r, -1, -1));
            using (var b = new SolidBrush(c)) ui.G.FillEllipse(b, RectangleF.Inflate(r, -4, -4));
            if (glyph != null) Text(ui.G, glyph, Semibold, 14, Theme.TextOn(c), x + size / 2, y + size / 2 - 1, AlignCenter);
        }

        static float Choice<TValue>(Ui ui, float cy, string label, TValue[] values, string[] names, TValue current, Action<TValue> set)
        {
            const float width = 186, height = 28;
            Text(ui.G, label, Regular, 13, ui.T.Text, Left, cy);
            var area = new RectangleF(Right - width, cy - height / 2, width, height);
            Fill(ui.G, area, 6, ui.T.Line);
            var w = width / values.Length;
            for (var i = 0; i < values.Length; i++)
            {
                var value = values[i];
                var cell = new RectangleF(area.X + i * w + 2, area.Y + 2, w - 4, height - 4);
                var over = ui.Click(cell, 4, () => set(value));
                var selected = Equals(value, current);
                if (selected) Fill(ui.G, cell, 4, ui.T.Accent);
                else if (over) Fill(ui.G, cell, 4, ui.T.Track);
                Text(ui.G, names[i], selected ? Semibold : Regular, 12, selected ? Theme.TextOn(ui.T.Accent) : ui.T.Text, cell.X + cell.Width / 2, cy, AlignCenter);
            }
            return cy + 36;
        }

        static float Switch(Ui ui, float cy, string label, bool on, Action run)
        {
            var row = new RectangleF(Left - 6, cy - 14, Right - Left + 12, 28);
            if (ui.Click(row, 4, run)) Fill(ui.G, row, 4, ui.T.Line);
            Text(ui.G, label, Regular, 13, ui.T.Text, Left, cy);
            var pill = new RectangleF(Right - 34, cy - 9, 34, 18);
            Fill(ui.G, pill, 9, on ? ui.T.Accent : ui.T.Track);
            var knob = on ? Theme.TextOn(ui.T.Accent) : ui.T.Text;
            using (var b = new SolidBrush(knob)) ui.G.FillEllipse(b, on ? pill.Right - 15 : pill.X + 3, cy - 6, 12, 12);
            return cy + 32;
        }
    }
}

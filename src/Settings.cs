using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ClaudeLimit
{
    /// <summary>User preferences, stored as JSON. Unknown or damaged values fall back to defaults.</summary>
    public class Settings
    {
        public static readonly string[] Appearances = { "auto", "dark", "light" };
        public static readonly string[] Styles = { "bars", "rings", "text" };
        public static readonly string[] Languages = { "auto", "tr", "en" };
        public static readonly int[] Intervals = { 2, 5, 10 };

        public string Palette = "claude";
        public string CustomColor = "#4FB6C2";
        public string Appearance = "auto"; // panel only; the widget always follows the taskbar
        public string Style = "bars";
        public string Language = "auto";
        public int RefreshMinutes = 2;
        public bool ShowRemaining = false;
        public bool ShowLogo = true;
        public bool ShowCountdown = true;
        public bool AllMonitors = true;

        static string FilePath { get { return Path.Combine(UsageClient.DataDir, "settings.json"); } }

        public static Settings Parse(string json)
        {
            Settings s;
            try { s = new JavaScriptSerializer().Deserialize<Settings>(json) ?? new Settings(); }
            catch (Exception) { return new Settings(); }

            var d = new Settings();
            if (s.Palette != "custom" && ClaudeLimit.Palette.Find(s.Palette) == null) s.Palette = d.Palette;
            if (s.CustomColor == null || !Regex.IsMatch(s.CustomColor, "^#[0-9A-Fa-f]{6}$")) s.CustomColor = d.CustomColor;
            if (Array.IndexOf(Appearances, s.Appearance) < 0) s.Appearance = d.Appearance;
            if (Array.IndexOf(Styles, s.Style) < 0) s.Style = d.Style;
            if (Array.IndexOf(Languages, s.Language) < 0) s.Language = d.Language;
            if (Array.IndexOf(Intervals, s.RefreshMinutes) < 0) s.RefreshMinutes = d.RefreshMinutes;
            return s;
        }

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public string ToJson() { return new JavaScriptSerializer().Serialize(this); }

        public static Settings Load()
        {
            try { return Parse(File.ReadAllText(FilePath)); }
            catch (IOException) { return new Settings(); }
            catch (UnauthorizedAccessException) { return new Settings(); }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(UsageClient.DataDir);
                File.WriteAllText(FilePath, ToJson());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [ScriptIgnore] // derived from CustomColor
        public Color Custom
        {
            get { return Color.FromArgb(255, Color.FromArgb(int.Parse(CustomColor.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture))); }
            set { CustomColor = "#" + (value.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture); }
        }
    }

    /// <summary>Interface language: Turkish or English.</summary>
    public static class L
    {
        public static bool English;

        public static string T(string tr, string en) { return English ? en : tr; }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(English ? "en-GB" : "tr-TR"); } }

        public static void Use(string language)
        {
            English = language == "en" || language == "auto" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "tr";
        }
    }

    /// <summary>A named colour theme: one accent for dark and one for light surfaces.</summary>
    public class Palette
    {
        public readonly string Id, Tr, En;
        public readonly Color OnDark, OnLight;

        Palette(string id, string tr, string en, int onDark, int onLight)
        {
            Id = id; Tr = tr; En = en;
            OnDark = Color.FromArgb(255, Color.FromArgb(onDark));
            OnLight = Color.FromArgb(255, Color.FromArgb(onLight));
        }

        // No yellow or red here: those mean "limit is close".
        public static readonly Palette[] All =
        {
            new Palette("claude", "Claude", "Claude", 0xDE7D5C, 0xC96442),
            new Palette("ocean", "Okyanus", "Ocean", 0x4FA3F7, 0x1F6FC4),
            new Palette("forest", "Orman", "Forest", 0x4CC38A, 0x1E8553),
            new Palette("violet", "Menekşe", "Violet", 0xA78BFA, 0x7048D8),
            new Palette("rose", "Gül", "Rose", 0xF27EB2, 0xC23A7A),
            new Palette("mono", "Mono", "Mono", 0xE0E0E0, 0x3A3A3A)
        };

        public static Palette Find(string id) { return Array.Find(All, p => p.Id == id); }
    }

    public class Theme
    {
        public Color Text, Muted, Track, Hover, Surface, Line, Accent, Warning, Critical;

        public static Theme Create(bool light, Settings s)
        {
            var t = light
                ? new Theme
                {
                    Text = Color.FromArgb(27, 27, 27), Muted = Color.FromArgb(96, 96, 96),
                    Track = Color.FromArgb(38, 0, 0, 0), Hover = Color.FromArgb(120, 255, 255, 255),
                    Surface = Color.FromArgb(249, 249, 249), Line = Color.FromArgb(28, 0, 0, 0),
                    Warning = Color.FromArgb(168, 110, 0), Critical = Color.FromArgb(196, 43, 28)
                }
                : new Theme
                {
                    Text = Color.FromArgb(255, 255, 255), Muted = Color.FromArgb(184, 184, 184),
                    Track = Color.FromArgb(46, 255, 255, 255), Hover = Color.FromArgb(18, 255, 255, 255),
                    Surface = Color.FromArgb(32, 32, 32), Line = Color.FromArgb(26, 255, 255, 255),
                    Warning = Color.FromArgb(240, 190, 70), Critical = Color.FromArgb(244, 90, 82)
                };
            var palette = Palette.Find(s.Palette);
            if (palette != null) t.Accent = light ? palette.OnLight : palette.OnDark;
            else
            {
                // A custom colour may be invisible on this surface; pull it towards the text colour until it is not.
                t.Accent = s.Custom;
                for (var i = 0; i < 10 && Contrast(t.Accent, t.Surface) < 3; i++) t.Accent = Mix(t.Accent, t.Text, 0.15f);
            }
            if (s.Palette != "claude" && s.Palette != "mono") t.Surface = Mix(t.Surface, t.Accent, 0.07f);
            return t;
        }

        public Color ForPercent(double p, Usage u)
        {
            if (u != null && p >= u.Critical) return Critical;
            if (u != null && p >= u.Warning) return Warning;
            return Accent;
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            return Color.FromArgb(a.A, (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }

        static double Luminance(Color c)
        {
            Func<byte, double> f = v => { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        }

        /// <summary>WCAG contrast ratio, 1 to 21.</summary>
        public static double Contrast(Color a, Color b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        public static Color TextOn(Color background)
        {
            return Contrast(Color.White, background) >= Contrast(Color.Black, background) ? Color.White : Color.Black;
        }
    }
}

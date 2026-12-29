using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace ClaudeLimit
{
    public class Limit
    {
        public string Name;
        public double Percent;
        public DateTime? ResetsAt; // UTC

        /// <summary>The window has rolled over since this value was read.</summary>
        public bool HasReset(DateTime utcNow) { return ResetsAt.HasValue && ResetsAt.Value <= utcNow; }
        public double PercentAt(DateTime utcNow) { return HasReset(utcNow) ? 0 : Percent; }
    }

    public class Share
    {
        public string Name;
        public double Percent; // of the weekly limit
    }

    public class Usage
    {
        public Limit Session;
        public Limit Weekly;
        public List<Limit> Scoped = new List<Limit>();
        public List<Share> Breakdown = new List<Share>();
        public double Warning = 75;
        public double Critical = 90;
        public DateTime FetchedAt; // UTC

        public static Usage Parse(string json, DateTime fetchedAtUtc)
        {
            var root = Json.Object(new JavaScriptSerializer().DeserializeObject(json));
            if (root == null) throw new FormatException("Unexpected usage response");

            var u = new Usage { FetchedAt = fetchedAtUtc };
            u.Session = Window(root, "five_hour");
            u.Weekly = Window(root, "seven_day");
            if (u.Session == null && u.Weekly == null) throw new FormatException("No limits in usage response");

            foreach (var item in Json.List(root, "limits"))
            {
                var limit = Json.Object(item);
                var scope = Json.Object(Json.Get(limit, "scope"));
                var percent = Json.Number(limit, "percent");
                if (scope == null || percent == null) continue;
                var model = Json.Object(Json.Get(scope, "model"));
                var name = Json.Text(model, "display_name");
                if (name == null) continue;
                u.Scoped.Add(new Limit { Name = name, Percent = percent.Value, ResetsAt = Json.Date(limit, "resets_at") });
            }

            var breakdown = Json.Object(Json.Get(root, "seven_day_breakdown"));
            foreach (var item in Json.List(breakdown, "rows"))
            {
                var row = Json.Object(item);
                var name = Json.Text(row, "display_name");
                var percent = Json.Number(row, "percent_of_limit");
                if (name != null && percent.HasValue && percent.Value > 0)
                    u.Breakdown.Add(new Share { Name = name, Percent = percent.Value });
            }

            var meter = Json.Object(Json.Get(root, "meter"));
            u.Warning = Json.Number(meter, "warning") ?? u.Warning;
            u.Critical = Json.Number(meter, "critical") ?? u.Critical;
            return u;
        }

        static Limit Window(Dictionary<string, object> root, string key)
        {
            var o = Json.Object(Json.Get(root, key));
            var percent = Json.Number(o, "utilization");
            if (percent == null) return null;
            return new Limit { Percent = percent.Value, ResetsAt = Json.Date(o, "resets_at") };
        }
    }

    static class Json
    {
        public static Dictionary<string, object> Object(object o) { return o as Dictionary<string, object>; }

        public static object Get(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v : null;
        }

        public static IEnumerable List(Dictionary<string, object> o, string key)
        {
            return Get(o, key) as object[] ?? new object[0];
        }

        public static string Text(Dictionary<string, object> o, string key) { return Get(o, key) as string; }

        public static double? Number(Dictionary<string, object> o, string key)
        {
            var v = Get(o, key);
            if (v is int || v is long || v is decimal || v is double)
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            return null;
        }

        public static DateTime? Date(Dictionary<string, object> o, string key)
        {
            DateTimeOffset d;
            var s = Text(o, key);
            if (s != null && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d))
                return d.UtcDateTime;
            return null;
        }
    }

    public static class Format
    {
        public static string Percent(double p) { var n = Math.Round(p).ToString(CultureInfo.InvariantCulture); return L.T("%" + n, n + "%"); }

        public static string Remaining(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "<1" + L.T("dk", "m");
            if (t.TotalHours < 1) return t.Minutes + L.T("dk", "m");
            if (t.TotalDays < 1) return t.Hours + L.T("s ", "h ") + t.Minutes + L.T("dk", "m");
            return (int)t.TotalDays + L.T("g ", "d ") + t.Hours + L.T("s", "h");
        }

        public static string Clock(DateTime local, DateTime nowLocal)
        {
            var time = local.ToString("HH:mm", L.Culture);
            var days = (local.Date - nowLocal.Date).Days;
            if (days == 0) return L.T("bugün ", "today ") + time;
            if (days == 1) return L.T("yarın ", "tomorrow ") + time;
            return local.ToString(days > 1 && days < 7 ? "dddd HH:mm" : "d MMMM HH:mm", L.Culture);
        }
    }

    public enum FetchStatus { Ok, NoCredentials, TokenExpired, RateLimited, Offline }

    public class FetchResult
    {
        public FetchStatus Status;
        public Usage Usage;
        public string Plan;
        public TimeSpan? RetryAfter;
    }

    /// <summary>
    /// Reads Claude Code's own sign-in and asks Anthropic for the account's limits.
    /// The credentials file is only ever read. The token is never refreshed here: refresh tokens
    /// rotate, so doing it could sign Claude Code out.
    /// </summary>
    public static class UsageClient
    {
        const string Url = "https://api.anthropic.com/api/oauth/usage";

        public static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeLimitWidget");
        static readonly string CachePath = Path.Combine(DataDir, "last-usage.json");

        static string CredentialsPath
        {
            get
            {
                var dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                if (string.IsNullOrEmpty(dir))
                    dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
                return Path.Combine(dir, ".credentials.json");
            }
        }

        public static FetchResult Fetch()
        {
            var result = new FetchResult { Status = FetchStatus.NoCredentials };
            string token;
            try
            {
                string text;
                using (var f = new FileStream(CredentialsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8)) text = r.ReadToEnd();

                var root = Json.Object(new JavaScriptSerializer().DeserializeObject(text));
                var oauth = Json.Object(Json.Get(root, "claudeAiOauth"));
                token = Json.Text(oauth, "accessToken");
                if (string.IsNullOrEmpty(token)) return result;
                result.Plan = Json.Text(oauth, "subscriptionType");

                var expires = Json.Number(oauth, "expiresAt");
                if (expires.HasValue && new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(expires.Value) <= DateTime.UtcNow)
                {
                    result.Status = FetchStatus.TokenExpired;
                    return result;
                }
            }
            catch (IOException) { return result; }
            catch (UnauthorizedAccessException) { return result; }
            catch (ArgumentException) { return result; } // half-written file; retried shortly

            result.Status = FetchStatus.Offline;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(Url);
                req.Timeout = req.ReadWriteTimeout = 15000;
                req.AllowAutoRedirect = false; // never forward the token to another host
                req.UserAgent = "claude-limit-widget/1.0";
                req.Headers["Authorization"] = "Bearer " + token;
                req.Headers["anthropic-beta"] = "oauth-2025-04-20";
                using (var res = req.GetResponse())
                using (var r = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                {
                    var json = r.ReadToEnd();
                    result.Usage = Usage.Parse(json, DateTime.UtcNow);
                    result.Status = FetchStatus.Ok;
                    SaveCache(json);
                }
            }
            catch (WebException e)
            {
                var res = e.Response as HttpWebResponse;
                if (res != null)
                {
                    if (res.StatusCode == HttpStatusCode.Unauthorized) result.Status = FetchStatus.TokenExpired;
                    if ((int)res.StatusCode == 429)
                    {
                        result.Status = FetchStatus.RateLimited;
                        int seconds;
                        if (int.TryParse(res.Headers["Retry-After"], out seconds) && seconds > 0)
                            result.RetryAfter = TimeSpan.FromSeconds(Math.Min(seconds, 3600));
                    }
                    res.Close();
                }
            }
            catch (IOException) { }
            catch (FormatException) { }
            catch (ArgumentException) { }
            return result;
        }

        /// <summary>Last known limits, so the widget is not blank after a reboot with an expired token.</summary>
        public static Usage LoadCache()
        {
            try { return Usage.Parse(File.ReadAllText(CachePath), File.GetLastWriteTimeUtc(CachePath)); }
            catch (Exception) { return null; }
        }

        static void SaveCache(string json)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(CachePath, json);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// Short-term memory: where Glide and the person have been and what was asked, for about three hours. Kept in memory only and gone when Glide closes.
/// Private windows never enter it. The model sees names and shortened addresses; the full address stays on this PC.
/// </summary>
sealed class History
{
    public sealed record Place(int Id, string App, string Title, string Url, IntPtr Hwnd) { public DateTime At = DateTime.Now; }
    readonly List<Place> places = []; readonly List<(string Ask, string Result, DateTime At)> deeds = []; int next; readonly object gate = new();
    static readonly TimeSpan Keep = TimeSpan.FromHours(3);

    public static string Tidy(string title) => Regex.Replace(Regex.Replace(title, @" [-–—] (Google Chrome|Microsoft\S* Edge|Mozilla Firefox|Brave|Opera|Vivaldi)( .*)?$", ""), @"^\(\d+\) ", "").Trim();
    public void Visit(Snap s, string url)
    {
        if (s.Outside || s.Secret || s.App is "" or "explorer" && s.Title == "" || s.App == "glide") return;
        var t = Tidy(s.Title); if (t == "" || Regex.IsMatch(t, @"^(new tab|untitled|about:blank|start page)$", RegexOptions.IgnoreCase)) return;
        lock (gate)
        {
            places.RemoveAll(p => DateTime.Now - p.At > Keep);
            var old = places.FindIndex(p => p.App == s.App && (url != "" ? p.Url == url : p.Title == t));
            if (old >= 0) { var p = places[old] with { Title = t, Hwnd = s.Hwnd }; p.At = DateTime.Now; places.RemoveAt(old); places.Add(p); return; }
            places.Add(new(++next, s.App, t, url, s.Hwnd)); if (places.Count > 60) places.RemoveAt(0);
        }
    }
    public void Did(string ask, string result) { if (ask.Trim() == "") return; lock (gate) { deeds.Add((Eyes.Clip(ask, 120), Eyes.Clip(result, 160), DateTime.Now)); if (deeds.Count > 20) deeds.RemoveAt(0); } }
    public Place? Find(int id) { lock (gate) return places.LastOrDefault(p => p.Id == id); }
    public void Forget() { lock (gate) { places.Clear(); deeds.Clear(); } }

    static string Ago(DateTime t) { var m = (DateTime.Now - t).TotalMinutes; return m < 1 ? "just now" : m < 60 ? $"{m:0} min ago" : $"{m / 60:0.#} h ago"; }
    static string Short(string url) { url = Regex.Replace(url, @"^[a-z]+://(www\.)?|[?#].*$", ""); return url.Length > 56 ? url[..55] + "…" : url; }
    /// <summary>The page in front is left out: it is already on the screen the model sees.</summary>
    public string Brief(IntPtr front, string title)
    {
        lock (gate)
        {
            var here = Tidy(title); var l = places.Where(p => DateTime.Now - p.At < Keep && !(p.Hwnd == front && p.Title == here)).TakeLast(10).Reverse().ToList(); var d = deeds.Where(x => DateTime.Now - x.At < Keep).TakeLast(6).ToList();
            var b = ""; if (d.Count > 0) b += "EARLIER REQUESTS, oldest first\n" + string.Join('\n', d.Select(x => $"- {Ago(x.At)}: \"{x.Ask}\" => {x.Result}")) + "\n";
            if (l.Count > 0) b += "PLACES VISITED, newest first (return to one with: back NUMBER)\n" + string.Join('\n', l.Select(p => $"{p.Id} {Private.Clean(Eyes.Clip(p.Title, 70))}{(p.Url != "" ? " · " + Private.Clean(Short(p.Url)) : " · " + p.App)} · {Ago(p.At)}")) + "\n";
            return b;
        }
    }
}

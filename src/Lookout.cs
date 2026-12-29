using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Glide;

/// <summary>
/// Waits for something in the background and speaks up when it happens. The screen is compared on this PC; a model is asked only when something that matters has changed.
/// Downloads and timers need no model at all. Private pages are never read, and nothing is watched unless the user asked.
/// </summary>
sealed class Lookout(Func<Eyes> sight, Func<string, string, Task<double?>> judge, Action<string> tell)
{
    readonly Lazy<Eyes> eyes = new(sight); readonly Dictionary<int, (string What, CancellationTokenSource Life)> jobs = []; int last; public Action<string>? Trace;
    public int Count { get { lock (jobs) return jobs.Count; } }
    public string Stop() { lock (jobs) { int n = jobs.Count; foreach (var j in jobs.Values) j.Life.Cancel(); jobs.Clear(); return n == 0 ? "I wasn't watching anything." : n == 1 ? "Stopped watching." : $"Stopped watching {n} things."; } }

    /// <summary>"in 300 TEXT" is a timer, "download" waits for downloads, anything else is a condition in this window.</summary>
    public string Start(string what, IntPtr h)
    {
        what = what.Trim(); if (what == "") return "FAILED"; lock (jobs) if (jobs.Count >= 5) return "FAILED: already watching five things"; Func<CancellationToken, Task<string>> job; string label = what;
        if (Regex.Match(what, @"^in (\d+)\s*(.*)$") is { Success: true } t) { int s = Math.Clamp(int.Parse(t.Groups[1].Value), 1, 86400); var note = t.Groups[2].Value.Trim(); label = "timer"; job = async ct => { await Task.Delay(s * 1000, ct); return note == "" ? "Time is up." : "Reminder: " + note; }; }
        else if (what.Equals("download", StringComparison.OrdinalIgnoreCase)) { var now = Unfinished(); if (now.Count == 0) return "FAILED: no download is running right now"; job = ct => Downloads(now, ct); }
        else { if (h == IntPtr.Zero) return "FAILED: there is no window to watch"; job = ct => Screen(eyes.Value, h, what, judge, () => null, Trace, ct); }
        var life = new CancellationTokenSource(); int id; lock (jobs) jobs[id = ++last] = (label, life);
        _ = Task.Run(async () => { try { var said = await job(life.Token); lock (jobs) if (!jobs.Remove(id)) return; tell(said); } catch (OperationCanceledException) { } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or InvalidOperationException) { lock (jobs) jobs.Remove(id); tell($"I had to stop watching for: {label}."); } });
        return "ok";
    }

    // ---- downloads: browsers keep an unfinished file under a temporary name, so its name alone tells ----------------

    static string Folder => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) is string p ? Environment.ExpandEnvironmentVariables(p) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    static HashSet<string> Unfinished() { try { return new DirectoryInfo(Folder).EnumerateFiles().Where(f => f.Extension.ToLowerInvariant() is ".crdownload" or ".part" or ".partial" && DateTime.Now - f.LastWriteTime < TimeSpan.FromHours(12)).Select(f => f.Name).ToHashSet(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    static async Task<string> Downloads(HashSet<string> first, CancellationToken ct)
    {
        // A finished file and a cancelled one both lose the temporary name. Only a new file means it arrived.
        var began = DateTime.Now; int calm = 0; while (calm < 2) { await Task.Delay(1000, ct); calm = Unfinished().Count == 0 ? calm + 1 : 0; }
        bool came = new DirectoryInfo(Folder).EnumerateFiles().Any(f => f.CreationTime >= began.AddHours(-12) && f.LastWriteTime >= began.AddSeconds(-5)); return came ? first.Count > 1 ? "Your downloads have finished." : "Your download has finished." : "The download stopped, but I don't see a finished file. It may have been cancelled.";
    }

    // ---- a condition in a window ---------------------------------------------------------------------------------

    static readonly HashSet<string> Small = ["the", "this", "that", "when", "there", "have", "with", "from", "page", "screen", "says", "shows", "gets", "been", "will", "and", "for", "are", "has", "its", "is", "my", "to", "a", "an", "it", "on", "in", "of"];
    /// <summary>Looks often and cheaply. A model is asked at once when the change mentions what is awaited, and ever less often for changes that do not.</summary>
    public static async Task<string> Screen(Eyes eyes, IntPtr h, string what, Func<string, string, Task<double?>> judge, Func<string?> interrupt, Action<string>? trace, CancellationToken ct)
    {
        var quoted = Regex.Match(what, "^[\"“](.+)[\"”]$"); var words = Regex.Matches(what.ToLowerInvariant(), @"[\p{L}\d]{3,}").Select(m => m.Value).Where(w => !Small.Contains(w)).ToArray(); bool digits = Regex.IsMatch(what, @"\d|percent|score|price|time|count|number", RegexOptions.IgnoreCase);
        string Plain(string s) => digits ? s : Regex.Replace(s, @"\d+", "#"); var seen = new HashSet<string>(); bool first = true, hot = false, fresh = false; double gap = 3; int asked = 0, looks = 0; var sw = Stopwatch.StartNew(); double next = 0, lookAt = 0;
        while (sw.Elapsed.TotalHours < 4)
        {
            ct.ThrowIfCancellationRequested(); if (interrupt() is { } why) return why; if (!Native.IsWindow(h)) return "The window I was watching was closed.";
            double t0 = sw.Elapsed.TotalSeconds; var s = eyes.Look(h); looks++; lookAt = sw.Elapsed.TotalSeconds - t0;
            if (!s.Secret && !s.Outside && !(first && s.Nodes.Count == 0))
            {
                if (quoted.Success) { if (s.Nodes.Any(n => !n.Off && (n.Name + " " + n.Value).Contains(quoted.Groups[1].Value, StringComparison.OrdinalIgnoreCase))) return $"It's there now: {quoted.Groups[1].Value}"; }
                else
                {
                    var lines = s.Nodes.Where(n => n.Name != "" || n.Value != "").Select(n => $"{n.Role} {n.Name} {n.Value} {n.State}").Append(s.Title).ToList(); var changed = lines.Where(l => !seen.Contains(Plain(l))).ToList(); int gone = first ? 0 : seen.Count(l => !lines.Select(Plain).Contains(l));
                    if (first || changed.Count > 0 || gone > 0) { fresh = true; hot |= first || changed.Any(l => words.Any(w => l.Contains(w.Length > 5 ? w[..5] : w, StringComparison.OrdinalIgnoreCase))); seen = lines.Select(Plain).ToHashSet(); }
                    double now = sw.Elapsed.TotalSeconds;
                    if (fresh && (now >= next || hot && now >= next - gap + 1.5) && asked < 150)
                    {
                        asked++; var p = await judge(what, Private.Clean(s.Full() + (changed.Count > 0 && !first ? "\nJUST CHANGED:\n" + string.Join('\n', changed.Take(25)) : ""))); trace?.Invoke($"  [watching: asked {asked} after {looks} looks, {now:0.0} s, {p:0.00}{(hot ? ", relevant change" : "")}]");
                        if (p is > .85) return $"It happened: {what}."; if (p != null) { fresh = hot = false; gap = Math.Min(30, gap * 1.4); } next = sw.Elapsed.TotalSeconds + gap;
                    }
                    first = false;
                }
            }
            // At most about a tenth of one processor core, however heavy the page.
            await Task.Delay((int)Math.Clamp(lookAt * 9000, 400, 4000), ct);
        }
        return "It did not happen within four hours, so I stopped watching.";
    }
}

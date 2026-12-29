using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Glide;

/// <summary>Where the time of a task goes. Only numbers are kept, on this PC: never the request, the app or anything on screen.</summary>
sealed class Meter
{
    public static readonly string[] Parts = ["thinking", "pointer", "page", "safety", "check", "approval", "user"];
    static string Path => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Glide", "timings.csv");
    /// <summary>Requests sent to an AI since the task began: decisions by the main model, by a backup model, for planning, and by the checker.</summary>
    static readonly int[] asked = new int[4]; public enum Ask { Main, Backup, Plan, Check }
    public static void Count(Ask a) => Interlocked.Increment(ref asked[(int)a]);
    public static string Asked => $"requests {asked.Sum()}: main {asked[0]}, backup {asked[1]}, planning {asked[2]}, checks {asked[3]}";
    readonly Dictionary<string, double> ms = []; int depth, human;
    /// <summary>The person is doing something or deciding. Time limits stand still meanwhile.</summary>
    public bool Human => Volatile.Read(ref human) > 0;
    public void Reset() { Array.Clear(asked); ms.Clear(); depth = 0; Volatile.Write(ref human, 0); }
    public double this[string part] => ms.GetValueOrDefault(part);
    /// <summary>Times a stretch. A stretch inside another counts once, for the outer one.</summary>
    public IDisposable Time(string part) { depth++; if (part is "user" or "approval") Interlocked.Increment(ref human); return new Span(this, part, depth == 1); }
    sealed class Span(Meter m, string part, bool counts) : IDisposable
    {
        readonly Stopwatch sw = Stopwatch.StartNew(); bool over;
        public void Dispose() { if (over) return; over = true; m.depth = Math.Max(0, m.depth - 1); if (part is "user" or "approval") Interlocked.Decrement(ref m.human); if (counts) m.ms[part] = m.ms.GetValueOrDefault(part) + sw.Elapsed.TotalMilliseconds; }
    }
    public string Line(double seconds) => string.Join(", ", Parts.Where(p => this[p] >= 1).Select(p => $"{p} {this[p] / 1000:0.00}")) + $", rest {Math.Max(0, seconds - Parts.Sum(p => this[p]) / 1000):0.00}";

    public void Save(string engine, string kind, Outcome o)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!); var old = File.Exists(Path) ? File.ReadAllLines(Path) : [];
            var row = string.Join(',', new[] { DateTime.Now.ToString("s"), engine, kind, o.Ok ? "ok" : o.Asking ? "asked" : "stopped", o.Seconds.ToString("0.00", CultureInfo.InvariantCulture), (o.Steps + 1).ToString() }.Concat(Parts.Select(p => (this[p] / 1000).ToString("0.00", CultureInfo.InvariantCulture))));
            File.WriteAllLines(Path, new[] { "time,engine,kind,result,seconds,turns," + string.Join(',', Parts) }.Concat(old.Skip(1).TakeLast(999)).Append(row));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    static List<string[]> Rows() { try { return File.Exists(Path) ? File.ReadAllLines(Path).Skip(1).Select(l => l.Split(',')).Where(r => r.Length == 6 + Parts.Length).ToList() : []; } catch (IOException) { return []; } }
    static double N(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : 0;
    static double Middle(IEnumerable<double> v) { var a = v.Order().ToArray(); return a.Length == 0 ? 0 : a[a.Length / 2]; }

    public static string Brief()
    {
        var r = Rows().TakeLast(30).Where(x => x[3] == "ok").ToList(); if (r.Count == 0) return "";
        return $"Your last {r.Count} finished tasks typically took {Middle(r.Select(x => N(x[4]))):0.0} seconds.";
    }
    public static string Report()
    {
        var all = Rows(); if (all.Count == 0) return "No tasks recorded yet.";
        return string.Join('\n', all.GroupBy(r => r[1] + " " + r[2]).Select(g =>
        {
            var ok = g.Where(r => r[3] == "ok").ToList(); double sum = Math.Max(.01, ok.Sum(r => N(r[4])));
            return $"{g.Key}: {g.Count()} tasks, {ok.Count} finished, typical {Middle(ok.Select(r => N(r[4]))):0.0} s, slowest {(ok.Count == 0 ? 0 : ok.Max(r => N(r[4]))):0.0} s, {(ok.Count == 0 ? 0 : ok.Average(r => N(r[5]))):0.0} turns\n   " + string.Join(", ", Parts.Select((p, i) => $"{p} {ok.Sum(r => N(r[6 + i])) / sum:P0}"));
        }));
    }
}

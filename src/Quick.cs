using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// Whole requests simple enough to need no model. Every pattern must match the entire sentence and point at exactly one thing;
/// anything else, or anything that fails, goes to the model as usual. Safety checks still run on the steps themselves.
/// </summary>
static partial class Quick
{
    [GeneratedRegex(@"^(?:(?:hey |ok(?:ay)? )?glide[, ]+)?(?:(?:please|can you|could you|would you|will you|just)\s+)*(.+?)(?:\s+(?:please|now|for me|thanks|thank you))*[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex Manners();
    [GeneratedRegex(@"^(?:open|launch|start|run|open up|bring up)\s+(?:the\s+)?(.+?)(?:\s+app)?$", RegexOptions.IgnoreCase)] private static partial Regex OpenIt();
    [GeneratedRegex(@"^(?:switch|go|change|go back)\s+to\s+(?:the\s+)?(.+?)(?:\s+(?:app|window))?$", RegexOptions.IgnoreCase)] private static partial Regex SwitchTo();
    [GeneratedRegex(@"^(?:open|go to|visit|take me to|navigate to|load)\s+((?:https?://)?(?:[a-z0-9-]+\.)+(?:com|org|net|io|dev|ai|app|co|in|uk|de|fr|es|tv|gg|edu|gov|me|info|xyz)(?:/\S*)?)$", RegexOptions.IgnoreCase)] private static partial Regex Address();
    [GeneratedRegex(@"^scroll\s+(up|down)(?:\s+(?:a (?:bit|little)|more|again|the page))?$", RegexOptions.IgnoreCase)] private static partial Regex ScrollIt();
    [GeneratedRegex(@"^(?:scroll|go|jump)\s+(?:all the way\s+)?(?:back\s+)?(?:to\s+(?:the\s+)?)?(top|bottom)(?:\s+of\s+(?:the|this)\s+page)?$", RegexOptions.IgnoreCase)] private static partial Regex Ends();
    [GeneratedRegex(@"^(pause|play|resume|unpause|mute|unmute)(?:\s+(?:it|this|that|(?:the |this )?(?:video|song|music|track|episode|movie|film|show|podcast|playback)))?$", RegexOptions.IgnoreCase)] private static partial Regex Media();
    [GeneratedRegex(@"^(?:click|press|tap|hit|click on|tap on)\s+(?:the\s+)?[""\u201c]?(.+?)[""\u201d]?(?:\s+(?:button|link|tab))?$", RegexOptions.IgnoreCase)] private static partial Regex ClickIt();

    [GeneratedRegex(@"^(?:open|make|create|add|give me|launch|start)(?: up)?\s+(?:me\s+)?(\d+|[a-z]+|a couple(?: of)?|a few)\s+(?:new |blank |empty |more |extra |browser |chrome |edge )*tabs?(?:\s+(?:in|on)\s+(?:chrome|edge|the browser|my browser))?(,?\s+(?:side (?:by|to|and) side|sidebyside|next to each other|beside each other|in split ?screen|split ?screen|in split view))?$", RegexOptions.IgnoreCase)] private static partial Regex Many();
    [GeneratedRegex(@"^(?:go to|switch to|open|show(?: me)?)\s+(?:the\s+)?(?:(next|previous|last|first|second|third|fourth|fifth)\s+tab|tab\s+(?:number\s+)?(\d+|[a-z]+))$|^(next|previous|last|first) tab$", RegexOptions.IgnoreCase)] private static partial Regex ToTab();
    [GeneratedRegex(@"^close\s+(?:(this|the current|current|my|the)\s+)?tab$", RegexOptions.IgnoreCase)] private static partial Regex CloseIt();
    static int Count(string s) => int.TryParse(s, out var n) ? n : s.ToLowerInvariant().Replace(" of", "") switch { "one" or "first" => 1, "two" or "second" or "a couple" => 2, "three" or "third" or "a few" => 3, "four" or "fourth" => 4, "five" or "fifth" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, "twelve" => 12, _ => 0 };

    public sealed record Plan(string Lines, string Said);

    /// <summary>Requests about tabs alone, which need no look at the page.</summary>
    public static bool Tabs(string goal) { var g = Tidy(goal); return Many().IsMatch(g) || ToTab().IsMatch(g) || CloseIt().IsMatch(g); }
    [GeneratedRegex(@"^(.+?)(?:\s*[,;.]\s*(?:and\s+)?(?:then|after that|afterwards|next)[\s,]+|\s+and\s+(?:then|after that)[\s,]+|\s+then\s+|,?\s+and\s+(?=(?:open|click|play|tell|show|find|read|go|write|type|scroll|select|press|search|look|draw|check|compare|summari[sz]e|pause|sort|filter|choose|pick|add|save|download|copy|work out)\b))(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Two();
    /// <summary>"First this, then that". When the first half is simple it is done here, and the model gets only the rest: less to wait for, and less for a weaker model to muddle.</summary>
    public static (string First, string Then)? Halves(string goal)
    {
        var g = Tidy(goal); if (goal.Length > 400 || !Two().IsMatch(g) || Regex.IsMatch(g, @"^(?:when|if|once|after|before|unless|until|don'?t|do not|never|tell me when|let me know)\b|\b(?:instead|unless|but not|except)\b", RegexOptions.IgnoreCase)) return null;
        var m = Two().Match(g); return (m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim());
    }
    /// <summary>The words of a request that is a search and nothing more. Then the results are the end of it.</summary>
    public static string? Sought(string goal)
    {
        var g = Tidy(goal); Match m; var what = (m = SearchOn().Match(g)).Success ? m.Groups[1].Value : (m = SearchFor().Match(g)).Success ? m.Groups[2].Value : (m = Regex.Match(g, @"^(?:search|look up)\s+(.+)$", RegexOptions.IgnoreCase)).Success ? m.Groups[1].Value : (m = Google().Match(g)).Success ? m.Groups[1].Value : "";
        what = what.Trim('"', '“', '”'); return what == "" || what.Length > 80 || goal.Contains('?') || g.StartsWith("look for", StringComparison.OrdinalIgnoreCase) || More().IsMatch(what) || Regex.IsMatch(what, @"^(?:the|this|my|these|all)\b.*\bfor\b", RegexOptions.IgnoreCase) || Regex.IsMatch(what, @"^(?:who|what|when|where|why|how (?:much|many|old|far|long|tall))\b", RegexOptions.IgnoreCase) ? null : what;
    }
    static string Tidy(string goal) => Regex.Replace(Manners().Match(goal.Trim()).Groups[1].Value, @"\s+", " ").Trim();
    public static Plan? For(string goal, Snap s, Apps apps)
    {
        if (goal.Length > 90 || goal.Contains('\n') || goal.Contains('?')) return null;
        var g = Tidy(goal); if (g == "") return null;
        bool web = Eyes.IsBrowser(s.App); Match m;
        if ((m = Address().Match(g)).Success) return new("go " + m.Groups[1].Value, $"Opened {m.Groups[1].Value}.");
        if ((m = Many().Match(g)).Success && Count(m.Groups[1].Value) is > 0 and <= 20 and var n)
        {
            if (m.Groups[2].Success) return n is >= 2 and <= 4 ? new("side " + string.Join(" | ", Enumerable.Repeat("new", n)), $"Opened {n} tabs side by side.") : null;
            return new("tabs " + n, n == 1 ? "Opened a new tab." : $"Opened {n} new tabs.");
        }
        if (web && (m = ToTab().Match(g)).Success) { var t = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value; var to = t.ToLowerInvariant() is "next" or "previous" or "last" or "first" ? t.ToLowerInvariant() : Count(t) is > 0 and var k ? k.ToString() : ""; if (to != "") return new("tab " + to, "Switched tab."); }
        if (web && CloseIt().IsMatch(g)) return new("close this", "Closed the tab.");
        if ((m = OpenIt().Match(g)).Success && apps.Exact(m.Groups[1].Value) is { Blocked: false } a) return new("open " + a.Name, $"{a.Name} is open.");
        if ((m = SwitchTo().Match(g)).Success && apps.Exact(m.Groups[1].Value) is { Blocked: false } b) return new("open " + b.Name, $"{b.Name} is in front.");
        if ((m = ScrollIt().Match(g)).Success) return new("scroll " + m.Groups[1].Value.ToLowerInvariant(), "Scrolled " + m.Groups[1].Value.ToLowerInvariant() + ".");
        if (web && (m = Ends().Match(g)).Success) { bool top = m.Groups[1].Value.Equals("top", StringComparison.OrdinalIgnoreCase); return new(top ? "scroll up far" : "scroll down far", top ? "Scrolled up." : "Scrolled down."); }
        switch (g.ToLowerInvariant())
        {
            case "volume up" or "turn up the volume" or "turn the volume up" or "louder" or "turn it up": return new("key volumeup\nkey volumeup\nkey volumeup", "Turned the volume up.");
            case "volume down" or "turn down the volume" or "turn the volume down" or "quieter" or "turn it down": return new("key volumedown\nkey volumedown\nkey volumedown", "Turned the volume down.");
            case "go back" or "back" or "previous page" when web: return new("key alt+left", "Went back.");
            case "go forward" or "forward" or "next page" when web && !s.Nodes.Any(n => n.Name.StartsWith("Next", StringComparison.OrdinalIgnoreCase)): return new("key alt+right", "Went forward.");
            case "refresh" or "reload" or "refresh the page" or "reload the page" or "refresh this page" when web: return new("key f5", "Reloaded the page.");
            case "new tab" or "open a new tab" or "open new tab" when web: return new("key ctrl+t", "Opened a new tab.");
        }
        if (Rule(g, s, apps) is { } rule) return rule;
        if ((m = Media().Match(g)).Success)
        {
            var want = m.Groups[1].Value.ToLowerInvariant() switch { "unpause" or "resume" or "play" => "play|resume", var w => w };
            var hit = s.Nodes.Where(n => n.Interactive && n.Enabled && n.Role == "button" && Regex.IsMatch(n.Name, $@"^(?:{want})(?: video| audio| track| music)?(?: \(\w\))?(?: keyboard shortcut \w)?$", RegexOptions.IgnoreCase)).ToList();
            return hit.Count == 1 ? new(want == "pause" ? "pause" : want == "play|resume" ? "resume" : "click " + hit[0].Id, m.Groups[1].Value.ToLowerInvariant() switch { "pause" => "Paused.", "mute" => "Muted.", "unmute" => "Unmuted.", _ => "Playing." }) : null;
        }
        if ((m = ClickIt().Match(g)).Success)
        {
            var hit = s.Nodes.Where(n => n.Interactive && n.Enabled && n.Name.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ToList();
            return hit.Count == 1 ? new("click " + hit[0].Id, $"Clicked {hit[0].Name}.") : null;
        }
        return null;
    }
}

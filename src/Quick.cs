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

    public sealed record Plan(string Lines, string Said);

    public static Plan? For(string goal, Snap s, Apps apps)
    {
        if (goal.Length > 90 || goal.Contains('\n') || goal.Contains('?')) return null;
        var g = Regex.Replace(Manners().Match(goal.Trim()).Groups[1].Value, @"\s+", " ").Trim(); if (g == "") return null;
        bool web = Eyes.IsBrowser(s.App); Match m;
        if ((m = Address().Match(g)).Success) return new("go " + m.Groups[1].Value, $"Opened {m.Groups[1].Value}.");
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
        if ((m = Media().Match(g)).Success)
        {
            var want = m.Groups[1].Value.ToLowerInvariant() switch { "unpause" or "resume" or "play" => "play|resume", var w => w };
            var hit = s.Nodes.Where(n => n.Interactive && n.Enabled && n.Role == "button" && Regex.IsMatch(n.Name, $@"^(?:{want})(?: video| audio| track| music)?(?: \(\w\))?(?: keyboard shortcut \w)?$", RegexOptions.IgnoreCase)).ToList();
            return hit.Count == 1 ? new("click " + hit[0].Id, m.Groups[1].Value.ToLowerInvariant() switch { "pause" => "Paused.", "mute" => "Muted.", "unmute" => "Unmuted.", _ => "Playing." }) : null;
        }
        if ((m = ClickIt().Match(g)).Success)
        {
            var hit = s.Nodes.Where(n => n.Interactive && n.Enabled && n.Name.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ToList();
            return hit.Count == 1 ? new("click " + hit[0].Id, $"Clicked {hit[0].Name}.") : null;
        }
        return null;
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace Glide;

/// <summary>More short requests that need no model: sites by name, tabs by name, searching, side by side, sums and the time. Anything that is not a clear match is left alone.</summary>
static partial class Quick
{
    static readonly Dictionary<string, string> Sites = new(StringComparer.OrdinalIgnoreCase)
    {
        ["youtube"] = "youtube.com", ["yt"] = "youtube.com", ["gmail"] = "mail.google.com", ["google"] = "google.com", ["google maps"] = "maps.google.com", ["maps"] = "maps.google.com", ["google drive"] = "drive.google.com", ["google docs"] = "docs.google.com", ["google sheets"] = "sheets.google.com",
        ["google calendar"] = "calendar.google.com", ["google translate"] = "translate.google.com", ["google photos"] = "photos.google.com", ["gemini"] = "gemini.google.com", ["wikipedia"] = "wikipedia.org", ["github"] = "github.com", ["git hub"] = "github.com", ["reddit"] = "reddit.com", ["twitter"] = "x.com", ["x.com"] = "x.com",
        ["instagram"] = "instagram.com", ["insta"] = "instagram.com", ["facebook"] = "facebook.com", ["whatsapp web"] = "web.whatsapp.com", ["linkedin"] = "linkedin.com", ["chatgpt"] = "chatgpt.com", ["chat gpt"] = "chatgpt.com", ["claude"] = "claude.ai", ["netflix"] = "netflix.com", ["spotify"] = "open.spotify.com",
        ["prime video"] = "primevideo.com", ["hotstar"] = "hotstar.com", ["twitch"] = "twitch.tv", ["pinterest"] = "pinterest.com", ["hacker news"] = "news.ycombinator.com", ["stack overflow"] = "stackoverflow.com", ["stackoverflow"] = "stackoverflow.com", ["duckduckgo"] = "duckduckgo.com", ["bing"] = "bing.com", ["notion"] = "notion.so", ["figma"] = "figma.com", ["canva"] = "canva.com",
        ["openstreetmap"] = "openstreetmap.org", ["excalidraw"] = "excalidraw.com",
    };
    static readonly Dictionary<string, string> Searches = new(StringComparer.OrdinalIgnoreCase)
    { ["youtube"] = "youtube.com/results?search_query=", ["google"] = "google.com/search?q=", ["wikipedia"] = "en.wikipedia.org/w/index.php?search=", ["github"] = "github.com/search?type=repositories&q=", ["google maps"] = "google.com/maps/search/", ["maps"] = "google.com/maps/search/", ["bing"] = "bing.com/search?q=", ["duckduckgo"] = "duckduckgo.com/?q=", ["reddit"] = "reddit.com/search/?q=", ["spotify"] = "open.spotify.com/search/" };

    [GeneratedRegex(@"^(?:open|go to|visit|take me to|launch|bring up|pull up|show me|load)\s+(?:up\s+)?(.+?)(?:\s+(?:website|site|page|homepage))?$", RegexOptions.IgnoreCase)] private static partial Regex Visit();
    [GeneratedRegex(@"^(?:open|launch|load|bring up|pull up)\s+(?:up\s+)?(.+?)(?:\s+(?:in|on|as)\s+(?:(?:separate|new|different|their own|\w+)\s+)?tabs)?$", RegexOptions.IgnoreCase)] private static partial Regex Several();
    [GeneratedRegex(@"^(?:open|put|show|place|arrange|have|keep|get|set)\s+(?:me\s+)?(.+?),?\s+(?:up\s+)?(?:side (?:by|to|and) side|next to each other|beside each other|in (?:a )?split ?(?:screen|view))$", RegexOptions.IgnoreCase)] private static partial Regex Beside();
    [GeneratedRegex(@"^(?:put|open|show|place)\s+(.+?)\s+(?:next to|beside|alongside)\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex Beside2();
    [GeneratedRegex(@"^(?:go to|switch to|jump to|go back to|show(?: me)?|open)\s+(?:the|my)\s+(.+?)\s+tab$", RegexOptions.IgnoreCase)] private static partial Regex NamedTab();
    [GeneratedRegex(@"^(?:close|shut)\s+(?:the|my)\s+(.+?)\s+tab$", RegexOptions.IgnoreCase)] private static partial Regex CloseNamed();
    [GeneratedRegex(@"^(?:close|shut)\s+(?:all\s+)?(?:of\s+)?(?:the\s+|my\s+)?other\s+tabs$|^close\s+(?:every|all)\s+tabs?\s+(?:except|but)\s+this(?: one)?$", RegexOptions.IgnoreCase)] private static partial Regex CloseRest();
    [GeneratedRegex(@"^(?:search|look)\s+(?:(?:on|in)\s+)?(?:(youtube|google|wikipedia|github|google maps|maps|bing|duckduckgo|reddit|spotify)\s+)?for\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex SearchFor();
    [GeneratedRegex(@"^(?:search for|search|look up|find)\s+(.+?)\s+on\s+(youtube|google|wikipedia|github|google maps|maps|bing|duckduckgo|reddit|spotify)$", RegexOptions.IgnoreCase)] private static partial Regex SearchOn();
    [GeneratedRegex(@"^google\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex Google();
    /// <summary>A second instruction, or a condition. Then the request is not a short one, whatever it starts with.</summary>
    [GeneratedRegex(@"\b(then|after|afterwards|until|unless|instead|except|before|if|when|while|don'?t|do not|never|not|without|also)\b|[,;]|\band\s+(open|click|play|tell|show|find|read|go|pick|choose|send|write|get|give|buy|add|save|copy|download|compare|let|see|check|watch|close|summari[sz]e|explain|pause|scroll|select|press|make|put|draw|take|look|search|order|book|say|type|sort|filter)\b", RegexOptions.IgnoreCase)] private static partial Regex More();

    [GeneratedRegex(@"^(?:tell|let|notify|alert|ping|warn|remind) me (?:know )?(?:when|once|as soon as|if|the moment)\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex TellMe();
    [GeneratedRegex(@"^(?:(?:the|my|this|that|all)\s+)*(?:file\s+)?downloads?\s+(?:(?:is|are|has|have|gets?)\s+)?(?:finish(?:es|ed)?|done|completed?s?|over|ready|ends?|ended)$", RegexOptions.IgnoreCase)] private static partial Regex Download();
    [GeneratedRegex(@"^(?:remind|tell|notify|alert) me in (\d+|[a-z]+|half an|an)\s*(seconds?|secs?|minutes?|mins?|hours?|hrs?)(?:\s+(?:to|that|about)\s+(.+))?$|^(?:set|start)(?: a| me a)? (?:timer|alarm) (?:for|of) (\d+|[a-z]+|half an|an)\s*(seconds?|secs?|minutes?|mins?|hours?|hrs?)$", RegexOptions.IgnoreCase)] private static partial Regex Timer();
    [GeneratedRegex(@"^(?:stop|cancel|end) (?:all )?(?:the )?(?:watching|waiting|timers?|reminders?)(?: (?:it|that|this|the (?:page|screen)))?$", RegexOptions.IgnoreCase)] private static partial Regex Unwatch();

    /// <summary>Things to wait for in the background.</summary>
    static Plan? Later(string g, Snap s)
    {
        Match m; if (Unwatch().IsMatch(g)) return new("unwatch", "No longer watching.");
        if ((m = Timer().Match(g)).Success)
        {
            string n = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[4].Value, unit = (m.Groups[2].Success ? m.Groups[2].Value : m.Groups[5].Value).ToLowerInvariant(), about = m.Groups[3].Value; double k = n.ToLowerInvariant() switch { "half an" => .5, "an" or "a" => 1, "fifteen" => 15, "twenty" => 20, "thirty" => 30, _ => Count(n) }; if (k <= 0) return null;
            double secs = k * (unit[0] == 's' ? 1 : unit[0] == 'm' ? 60 : 3600); return secs > 86400 ? null : new($"notify in {secs:0} {about}".Trim(), $"Okay, I'll remind you in {n} {unit}.");
        }
        if (!(m = TellMe().Match(g)).Success) return null; var what = m.Groups[1].Value; if (Download().IsMatch(what)) return new("notify download", "Okay, I'll tell you when the download finishes.");
        return s.Hwnd == default || s.Secret || s.Outside || Regex.IsMatch(what, @"\b(then|after|unless|instead|also)\b|[,;]|\band\s+(open|click|play|send|press|close|pause|go|buy|download|reply|refresh)\b|\b(e-?mail|mail|message|text|call|whatsapp)\b.*\b(arrives?|comes?|from)\b|\b\d{1,2}(:\d\d)? ?(am|pm|o'?clock)\b", RegexOptions.IgnoreCase) ? null : new("notify " + what, "Okay, I'm watching this window. I'll tell you.");
    }

    static string? Place(string s, Apps apps, bool web)
    {
        s = Regex.Replace(s.Trim(), @"^(?:the|my)\s+", "", RegexOptions.IgnoreCase).Trim(); if (s == "") return null;
        if (Regex.IsMatch(s, "^this(?: page| tab| window| one| site)?$", RegexOptions.IgnoreCase)) return "this";
        if (Regex.IsMatch(s, "^(?:a |an )?(?:new|blank|empty)(?: tab| window| page)?$", RegexOptions.IgnoreCase)) return "new";
        if (web && Regex.Match(s, @"^(.+?)\s+tab$", RegexOptions.IgnoreCase) is { Success: true } t) return More().IsMatch(t.Groups[1].Value) ? null : "\"" + t.Groups[1].Value + "\"";
        if (apps.Exact(s) is { Blocked: false } a && !Sites.ContainsKey(s)) return a.Name; if (Sites.TryGetValue(s, out var url)) return url;
        return Regex.IsMatch(s, @"^(?:https?://)?(?:[a-z0-9-]+\.)+(?:com|org|net|io|dev|ai|app|co|in|uk|de|fr|es|tv|gg|edu|me|info)(?:/\S*)?$", RegexOptions.IgnoreCase) ? s : null;
    }
    static List<string?> Places(string list, Apps apps, bool web) => Regex.Split(list, @"\s*,\s*(?:and\s+)?|\s+and\s+|\s*&\s*|\s+plus\s+", RegexOptions.IgnoreCase).Where(x => x.Trim() != "").Select(x => Place(x, apps, web)).ToList();
    static bool Site(string? s) => s != null && s.Contains('.');
    static string Name(string place) => place.Trim('"') is var p && Sites.FirstOrDefault(x => x.Value == p).Key is { } k && k.Length > 2 ? char.ToUpperInvariant(k[0]) + k[1..] : p;

    static Plan? Rule(string g, Snap s, Apps apps)
    {
        if (Later(g, s) is { } later) return later;
        bool web = Eyes.IsBrowser(s.App); Match m;
        if (CloseRest().IsMatch(g)) return web ? new("close others", "Closed the other tabs.") : null;
        if ((m = Beside().Match(g)).Success || (m = Beside2().Match(g)).Success)
        {
            if (Regex.IsMatch(g, @"\b(then|after|until|unless|instead|without|don'?t|not|also|if)\b", RegexOptions.IgnoreCase)) return null; var l = m.Groups.Count > 2 && m.Groups[2].Success ? [Place(m.Groups[1].Value, apps, web), Place(m.Groups[2].Value, apps, web)] : Places(m.Groups[1].Value, apps, web);
            return l.Count is >= 2 and <= 4 && l.All(x => x != null) && l.Distinct().Count() == l.Count ? new("side " + string.Join(" | ", l), "Side by side: " + string.Join(", ", l.Select(x => Name(x!))) + ".") : null;
        }
        if (web && (m = CloseNamed().Match(g)).Success && !More().IsMatch(m.Groups[1].Value) && !Regex.IsMatch(m.Groups[1].Value, "^(first|second|third|last|other|next|previous|current|right|left|new|active)$", RegexOptions.IgnoreCase)) return new($"close \"{m.Groups[1].Value}\"", $"Closed the {m.Groups[1].Value} tab.");
        if (web && (m = NamedTab().Match(g)).Success && !More().IsMatch(m.Groups[1].Value) && Count(m.Groups[1].Value) == 0)
        {
            // The page may have a tab of that name itself. Then the model decides which one is meant.
            var name = m.Groups[1].Value; int line = s.Nodes.Where(n => n.Role == "document").Select(n => n.R.T).DefaultIfEmpty(0).Min(); return s.Nodes.Any(n => n.Role == "tab" && n.R.T >= line && line > 0 && n.Name.Contains(name, StringComparison.OrdinalIgnoreCase)) ? null : new($"tab \"{name}\"", $"On the {name} tab.");
        }
        if ((m = SearchOn().Match(g)).Success && !More().IsMatch(m.Groups[1].Value)) return Search(m.Groups[2].Value, m.Groups[1].Value);
        if ((m = SearchFor().Match(g)).Success && !More().IsMatch(m.Groups[2].Value))
        {
            var what = m.Groups[2].Value.Trim('"', '“', '”'); if (m.Groups[1].Success) return Search(m.Groups[1].Value, what);
            // On a page with exactly one search box, that is the one. It sits below the address bar.
            if (!web || g.StartsWith("look", StringComparison.OrdinalIgnoreCase)) return null; int top = Native.Bounds(s.Hwnd).T; var line = s.Nodes.Where(n => n.Role == "document").Select(n => n.R.T).DefaultIfEmpty(top + 90).Min();
            var box = s.Nodes.Where(n => n.Editable && n.Enabled && !n.Off && !n.Password && n.R.T >= line && n.Role is "edit" or "combobox" && Regex.IsMatch(n.Name + " " + n.AutoId, @"(?i)\bsearch\b") && !Regex.IsMatch(n.Name, @"(?i)address")).ToList();
            return box.Count == 1 ? new($"type {box[0].Id} {what}\nenter", $"Here are the results for \"{what}\".") : null;
        }
        if ((m = Google().Match(g)).Success && !More().IsMatch(m.Groups[1].Value) && !Sites.ContainsKey("google " + m.Groups[1].Value) && apps.Exact(g) == null) return Search("google", m.Groups[1].Value);
        if ((m = Visit().Match(g)).Success && Place(m.Groups[1].Value, apps, false) is { } one && Site(one)) return new("go " + one, $"Opened {Name(one)}.");
        if ((m = Several().Match(g)).Success && Places(m.Groups[1].Value, apps, false) is { Count: >= 2 and <= 12 } many && many.All(Site)) return new("tabs " + string.Join(' ', many), $"Opened {string.Join(", ", many.Select(x => Name(x!)))}.");
        switch (g.ToLowerInvariant())
        {
            case "zoom in" when web: return new("key ctrl+plus", "Zoomed in."); case "zoom out" when web: return new("key ctrl+minus", "Zoomed out.");
            case "reopen the closed tab" or "reopen closed tab" or "reopen that tab" or "reopen the last tab" or "bring back that tab" or "undo close tab" when web: return new("key ctrl+shift+t", "Reopened it.");
            case "show the desktop" or "show desktop" or "show me the desktop": return new("key win+d", "Here is the desktop.");
        }
        return null;
    }
    static Plan Search(string site, string what) => new($"go {Searches[site]}{Uri.EscapeDataString(what.Trim('"', '“', '”'))}", $"Here are the results for \"{what.Trim('"', '“', '”')}\".");

    // ---- questions this PC can answer itself ---------------------------------------------------------------------

    [GeneratedRegex(@"^(?:what(?:'s| is| does)|whats|how much is|calculate|compute|work out|solve)?\s*(-?[\d.,]+(?:\s*(?:%|percent)\s*of\s*[\d.,]+|(?:\s*(?:\+|-|−|\*|x|×|/|÷|plus|minus|times|multiplied by|divided by|over)\s*-?[\d.,]+)+))\s*(?:=|equals?|make)?$", RegexOptions.IgnoreCase)] private static partial Regex Sum();
    /// <summary>Sums, the time and the date. Null for anything else.</summary>
    public static string? Answer(string goal)
    {
        if (goal.Length > 80 || goal.Contains('\n')) return null; var g = Tidy(goal.Trim().TrimEnd('?', ' ')).TrimEnd('?', ' ');
        switch (Regex.Replace(g.ToLowerInvariant(), "^(?:tell me |hey )+", ""))
        {
            case "what time is it" or "what's the time" or "whats the time" or "what is the time" or "the time" or "time": return "It is " + DateTime.Now.ToString("t", CultureInfo.CurrentCulture) + ".";
            case "what's the date" or "whats the date" or "what is the date" or "what's the date today" or "what is today's date" or "what's today's date" or "what day is it" or "what day is it today" or "what is the date today" or "what day is today": return "It is " + DateTime.Now.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture) + ".";
        }
        if (Sum().Match(g) is not { Success: true } m || !Regex.IsMatch(g, @"\d")) return null; var e = m.Groups[1].Value.ToLowerInvariant(); if (Regex.IsMatch(e, @"^\d{1,4}[-/]\d{1,2}([-/]\d{1,4})?$")) return null; // a date, or a fraction someone typed
        var t = Regex.Matches(e, @"[\d.,]+|%|percent|\+|−|-|\*|x|×|/|÷|plus|minus|times|multiplied by|divided by|over|of").Select(x => x.Value).ToList(); if (t.Any(x => char.IsDigit(x[0]) && !Regex.IsMatch(x, @"^(\d+|\d{1,3}(,\d{2,3})+)(\.\d+)?$"))) return null;
        try
        {
            decimal N(string x) => decimal.Parse(x.Replace(",", ""), CultureInfo.InvariantCulture); static string Op(string x) => x switch { "plus" => "+", "minus" or "−" => "-", "x" or "×" or "times" or "multiplied by" => "*", "÷" or "divided by" or "over" => "/", _ => x };
            if (t.Contains("of")) return $"{t[0]}% of {t[^1]} is {Show(N(t[0]) * N(t[^1]) / 100)}.";
            var nums = new List<decimal>(); var ops = new List<string>(); int sign = 1; bool want = true;
            foreach (var x in t) { if (char.IsDigit(x[0]) || x[0] == '.') { if (!want) return null; var v = sign * N(x); sign = 1; want = false; if (ops.Count > 0 && ops[^1] is "*" or "/") { if (ops[^1] == "/" && v == 0) return "You can't divide by zero."; nums[^1] = ops[^1] == "*" ? nums[^1] * v : nums[^1] / v; ops.RemoveAt(ops.Count - 1); } else nums.Add(v); } else if (want) { if (Op(x) != "-") return null; sign = -sign; } else { ops.Add(Op(x)); want = true; } }
            if (want || nums.Count == 0) return null; var r = nums[0]; for (int i = 0; i < ops.Count; i++) r = ops[i] == "+" ? r + nums[i + 1] : r - nums[i + 1];
            return $"{Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ")} = {Show(r)}";
        }
        catch (Exception x) when (x is OverflowException or FormatException) { return null; }
    }
    static string Show(decimal v) => Math.Round(v, 8).ToString("#,0.########", CultureInfo.InvariantCulture);

    public static void SelfTest()
    {
        var apps = new Apps(); Node B(int id, string role, string name, int y, bool edit = false) => new() { Id = id, Role = role, Name = name, Interactive = true, Editable = edit, R = new() { L = 10, T = y, R = 200, B = y + 20 } };
        var page = new Snap { Hwnd = 1, App = "chrome", Title = "Shop", Nodes = [B(1, "edit", "Address and search bar", 40, true), B(2, "document", "Shop", 90), B(3, "edit", "Search products", 120, true), B(4, "tab", "Reviews", 300)] };
        (string Say, string? Do)[] c = [
            ("open youtube", "go youtube.com"), ("go to gmail", "go mail.google.com"), ("open the github website", "go github.com"), ("Glide, please open wikipedia", "go wikipedia.org"), ("open youtube, wikipedia and github", "tabs youtube.com wikipedia.org github.com"), ("open youtube and gmail in separate tabs", "tabs youtube.com mail.google.com"), ("open reddit, youtube in new tabs please", "tabs reddit.com youtube.com"), ("open github and example.com", "tabs github.com example.com"),
            ("put youtube and wikipedia side by side", "side youtube.com | wikipedia.org"), ("open youtube and gmail side to side", "side youtube.com | mail.google.com"), ("put this and the calculator side by side", "side this | Calculator"), ("put this page and youtube next to each other", "side this | youtube.com"), ("show the tea tab and the coffee tab side by side", "side \"tea\" | \"coffee\""), ("put youtube next to wikipedia", "side youtube.com | wikipedia.org"), ("open youtube, reddit and github side by side", "side youtube.com | reddit.com | github.com"),
            ("close the coffee tab", "close \"coffee\""), ("close all the other tabs", "close others"), ("close other tabs", "close others"), ("close every tab except this one", "close others"), ("go to the coffee tab", "tab \"coffee\""), ("switch to my gmail tab", "tab \"gmail\""),
            ("search for wireless keyboards", "type 3 wireless keyboards\nenter"), ("search for salt and pepper grinders", "type 3 salt and pepper grinders\nenter"), ("search youtube for how to tie a tie", "go youtube.com/results?search_query=how%20to%20tie%20a%20tie"), ("search cute cats on youtube", "go youtube.com/results?search_query=cute%20cats"), ("search for ada lovelace on wikipedia", "go en.wikipedia.org/w/index.php?search=ada%20lovelace"), ("google best pizza in pune", "go google.com/search?q=best%20pizza%20in%20pune"), ("zoom in", "key ctrl+plus"), ("reopen closed tab", "key ctrl+shift+t"),
            ("tell me when the download finishes", "notify download"), ("let me know when my downloads are done", "notify download"), ("tell me when the order is ready", "notify the order is ready"), ("remind me in 10 minutes to stretch", "notify in 600 stretch"), ("set a timer for five minutes", "notify in 300"), ("remind me in half an hour to call mum", "notify in 1800 call mum"), ("stop watching", "unwatch"),
            ("tell me when the ad ends and click skip", null), ("tell me when I get an email from Sam", null), ("tell me when it is 5 pm", null), ("tell me about tea", null), ("when the video ends, close the tab", null),
            // Not clear enough, or more than one thing: these belong to the model.
            ("don't close the coffee tab", null), ("close the coffee tab and open youtube", null), ("close the coffee and tea tabs", null), ("get rid of that coffee thing", null), ("search for shoes and open the first result", null), ("search for shoes then sort by price", null), ("search for a good laptop, compare prices", null), ("open youtube and play some music", null), ("open youtube and search for cats", null), ("open the youtube video about cats", null), ("open my email", null), ("open wikipedia and tell me about tea", null),
            ("put youtube and my notes side by side", null), ("put the sofa and the lamp side by side", null), ("open the reviews tab", null), ("go to the second tab", "tab 2"), ("close the last tab", null), ("open github and the second result", null), ("google is slow today, why", null), ("search my email for invoices", null), ("open amazon and buy a kettle", null), ("open youtube if it is not open", null), ("side by side", null), ("open netflix after this", null), ("look for my keys", null), ("open youtube and youtube side by side", null), ("play youtube", null), ("search", null), ("open google", "go google.com"), ("open google maps", "go maps.google.com")];
        int bad = 0; foreach (var (say, want) in c) { var got = For(say, page, apps)?.Lines; if (!string.Equals(got, want, StringComparison.OrdinalIgnoreCase)) { bad++; Console.WriteLine($"FAIL rule: \"{say}\" -> {got ?? "model"}, expected {want ?? "model"}"); } }
        (string Q, string? A)[] sums = [("what is 347 times 89?", "30,883"), ("347*89", "30,883"), ("18 percent of 2450", "441"), ("what's 18% of 2,450", "441"), ("10 / 4", "2.5"), ("2 + 3 * 4", "14"), ("10 minus 3 minus 2", "5"), ("5 - -2", "7"), ("1,00,000 plus 1", "100,001"), ("7 / 0", "zero"), ("what is 5", null), ("24/12", null), ("2026-12-30", null), ("play episode 2 x 3 times", null), ("what is 5 times the population of india", null), ("open calculator and work out 3 times 4", null), ("call 555-1234", null), ("555-1234", "-679"), ("3 plus", null), ("what is the time in tokyo", null), ("what is 3 times 4 and why", null)];
        foreach (var (q, a) in sums) { var got = Answer(q); if (a == null ? got != null : got == null || !got.Contains(a)) { bad++; Console.WriteLine($"FAIL answer: \"{q}\" -> {got ?? "model"}, expected {a ?? "model"}"); } }
        (string Say, string? A, string? B)[] two = [("put this page and youtube side by side, then open the article about Coffee", "put this page and youtube side by side", "open the article about Coffee"), ("open youtube and search for cats", "open youtube", "search for cats"), ("open Calculator and then work out 3 times 4", "open Calculator", "work out 3 times 4"), ("open youtube and gmail", null, null), ("when the video ends then close the tab", null, null), ("search for salt and pepper", null, null), ("open wikipedia", null, null)];
        foreach (var (say, a, b) in two) if (Halves(say) is var h && (h?.First != a || h?.Then != b)) { bad++; Console.WriteLine($"FAIL halves: \"{say}\" -> {h}"); }
        (string Say, string? What)[] seek = [("search for wireless keyboards", "wireless keyboards"), ("search youtube for how to tie a tie", "how to tie a tie"), ("search Dark", "Dark"), ("google best pizza in pune", "best pizza in pune"), ("search for shoes and open the first result", null), ("look up who wrote Dune", null), ("search for the cheapest kettle, then buy it", null), ("open youtube", null), ("look for my keys", null), ("search the page for refunds", null)];
        foreach (var (say, w) in seek) if (Sought(say) != w) { bad++; Console.WriteLine($"FAIL sought: \"{say}\" -> {Sought(say) ?? "none"}"); }
        int all = c.Length + sums.Length + two.Length + seek.Length; Console.WriteLine($"local rules {all - bad}/{all}");
    }
}

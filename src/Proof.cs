using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// What can be told on this PC about a step or a claim, from the words and the screen alone, before any model is asked:
/// a claim the screen contradicts, an answer without an answer in it, a control whose name only looks like the right one.
/// </summary>
static partial class Proof
{
    const RegexOptions I = RegexOptions.IgnoreCase;

    // ---- claims ---------------------------------------------------------------------------------------------------
    [GeneratedRegex(@"\b(?:(?:is|it'?s|are|was|now|been|have|i'?ve|i) )?paused\b", I)] private static partial Regex SaysPaused();
    [GeneratedRegex(@"\b(?:is|it'?s|are|now|started|began|resumed)(?: now)? (?:playing|running)\b|\bi (?:started|resumed|played)\b", I)] private static partial Regex SaysPlaying();
    [GeneratedRegex(@"\bi(?:'ve| have)? (?:already |just |now )?(?<v>sent|posted|published|submitted|bought|purchased|ordered|booked|deleted|removed|replied|shared|paid)\b|\b(?:has|have|was|were) (?:been )?(?<v>sent|posted|published|submitted|bought|purchased|ordered|booked|deleted|removed|shared|paid)\b", I)] private static partial Regex SaysDone();
    [GeneratedRegex(@"\b(?:not|never|without|didn'?t|haven'?t|hasn'?t|couldn'?t|can'?t|no longer|unable|before)\b", I)] private static partial Regex Denies();
    [GeneratedRegex(@"^(?:(?<pause>pause|pausieren|anhalten|pausar?|mettre en pause|metti in pausa|(?:वीडियो )?रोकें|一時停止|暂停|暫停|일시중지)|(?<play>play|resume|abspielen|wiedergabe|fortsetzen|reproducir|reanudar|lecture|lire|reprendre|riproduci|riprendi|reproduzir|retomar|(?:वीडियो )?चलाएं|再生|播放|재생))(?: (?:video|audio|track|music|vidéo|vídeo))?(?: \(\w\)| (?:keyboard )?shortcut \w)?$", I)] private static partial Regex Button();
    /// <summary>What a player's button offers, in the usual languages: true for pause, so it is playing; false for play; null when it is no such button. "Play S1 E1" is none.</summary>
    public static bool? Offers(string name) => Button().Match(name.Trim()) is { Success: true } m ? m.Groups["pause"].Success : null;
    [GeneratedRegex(@"(?m)^(?:click|double|enter|key|clickat|close|play|go|type)\b[^\r\n]*-> (?!FAILED|already|not )", I)] private static partial Regex Acted();
    [GeneratedRegex(@"(?m)^(?!done|note|say|read|find|look|ask)[a-z]+\b[^\r\n]* -> (?!FAILED|already|not )", I)] private static partial Regex Any();

    /// <summary>Why the claim cannot be true, or null. Only plain contradictions count; doubt is left to the checking model.</summary>
    public static string? Against(string claim, Snap now, string did)
    {
        if (now.Outside || now.Secret) return null; var said = Denies().IsMatch(claim) ? "" : claim;
        var buttons = now.Nodes.Where(n => n.Role is "button" or "splitbutton").Select(n => Offers(n.Name)).ToList(); bool offersPause = buttons.Contains(true), offersPlay = buttons.Contains(false);
        if (SaysPaused().IsMatch(said) && offersPause && !offersPlay) return "it is still playing: the player's button says Pause. Use the line pause, which checks itself";
        if (SaysPlaying().IsMatch(said) && offersPlay && !offersPause) return "it is not playing: the player's button says Play. Use the line resume, which checks itself";
        if (SaysDone().Match(said) is { Success: true } m && !Acted().IsMatch(did)) return $"nothing was {m.Groups["v"].Value.ToLowerInvariant()}: no step of this task did that";
        foreach (Match t in Regex.Matches(said, @"\bturned (on|off) (?:the )?([\w ]{3,40}?)(?=[.,!]|$)|\b(?:the )?([\w ]{3,40}?) is (?:now )?(on|off)\b", I))
        {
            string on = (t.Groups[1].Value + t.Groups[4].Value).ToLowerInvariant(), what = (t.Groups[2].Value + t.Groups[3].Value).Trim(); var hit = now.Nodes.Where(n => n.Role is "checkbox" or "button" && n.State is "[on]" or "[off]" && n.Name.Equals(what, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hit.Count == 1 && hit[0].State != $"[{on}]") return $"\"{hit[0].Name}\" is still {hit[0].State.Trim('[', ']')}";
        }
        return null;
    }
    /// <summary>Something was asked to be done, and no step did anything at all.</summary>
    public static bool Idle(string did) => !Any().IsMatch(did);

    // ---- answers --------------------------------------------------------------------------------------------------
    [GeneratedRegex(@"^\W*(?:(?:i(?:'ve| have)? )?(?:found|looked up|checked|calculated|worked out|solved|read|got|searched(?: for)?|opened)\b(?!.*[:=\d""“]).*|(?:here (?:is|are)|this is|these are) (?:the |your )?(?:answer|results?|information|info|details?|page|price|list|summary)s?(?! (?:is|are)\b)[^:=\d]*|(?:the |your )?(?:answer|results?|information|info|details?|price|number|summary|page|calculation|total|time)s? (?:is|are) (?:now )?(?:shown|displayed|visible|listed|open(?:ed)?|ready|available|there|here|on (?:the |your )?(?:screen|page))\b.*)\W*$", I)] private static partial Regex Vague();
    [GeneratedRegex(@"\bhow (?:much|many|long|far|old|big|tall|often|high|deep|heavy)\b|\b(?:what|which) (?:is|was|are|'s)? ?(?:the )?(?:\w+ )?(?:price|cost|number|total|sum|date|year|time|age|population|height|score|temperature|percentage|version)\b|\bwhat(?:'s| is| does)?\b.*\bcosts?\b|\d\s*[-+*/x×÷%^]\s*\d|\b\d+ (?:percent|times|plus|minus|divided by)\b", I)] private static partial Regex WantsNumber();
    [GeneratedRegex(@"\d|\b(?:zero|none|no|one|once|two|twice|three|four|five|six|seven|eight|nine|ten|eleven|twelve|dozen|twenty|thirty|forty|fifty|hundred|thousand|million|billion|half|free|single|both|today|tomorrow|yesterday|not (?:shown|listed|given|available|on)|january|february|march|april|may|june|july|august|september|october|november|december)\b", I)] private static partial Regex HasNumber();
    /// <summary>It says that there is an answer, but not what it is.</summary>
    public static bool Hollow(string goal, string answer) => Vague().IsMatch(answer) || WantsNumber().IsMatch(goal) && !HasNumber().IsMatch(answer);
    /// <summary>Figures in an answer that appear neither in what was asked nor in anything that was read.</summary>
    public static bool Unseen(string answer, string evidence)
    {
        static string Bare(string s) => Regex.Replace(s, @"(?<=\d)[,\u00a0\u202f ](?=\d{2,3}\b)", ""); var seen = Bare(evidence); return Regex.Matches(Bare(answer), @"\d+(?:[.:]\d+)?").Any(m => m.Value.Length > 1 && !seen.Contains(m.Value));
    }

    // ---- names ----------------------------------------------------------------------------------------------------
    static string Letters(string s) => string.Concat(s.Where(char.IsLetter)).ToLowerInvariant();
    /// <summary>The same control, but it now says something else: Pause became Resume, or a list moved on beneath the pointer. Counters and clocks do not count.</summary>
    public static bool Renamed(Node was, Node now) => !was.Editable && was.Name != now.Name && Letters(was.Name) is { Length: > 0 } a && Letters(now.Name) is { Length: > 0 } b && a != b && !a.StartsWith(b) && !b.StartsWith(a);
    static string Title(string name) => Regex.Replace(name, @"\s*(?:[(\[:·|–—].*| - .*|,.*)$|\s+\d{4}$", "").Trim();
    static bool Says(string text, string phrase) => phrase.Length > 1 && Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(phrase) + @"(?![\p{L}\p{N}])", I);
    /// <summary>"From Scratch" when the user said "From" and that is on the screen as well. Returns the one that was meant.</summary>
    public static Node? Twin(string goal, Node n, IEnumerable<Node> all)
    {
        var t = Title(n.Name); if (t.Length < 3 || n.Editable || Says(goal, t)) return null;
        return all.FirstOrDefault(m => m.Id != n.Id && m.Interactive && m.Enabled && m.Role == n.Role && Title(m.Name) is { Length: > 1 } u && u.Length < t.Length && Says(t, u) && Says(goal, u) && (u.Length > 3 || Regex.IsMatch(goal, @"(?<![\p{L}])" + Regex.Escape(u) + @"(?![\p{L}])")));
    }
    /// <summary>A label that only begins like the one looked for: "Delete all" for "Delete". What follows must be a mere addition, or part of the request.</summary>
    public static bool SameLabel(string want, string name, string goal, bool editable)
    {
        if (editable || want.Any(char.IsDigit) || want.Split(' ').Length > 2) return true; var more = name[want.Length..].TrimStart(); if (more == "" || !char.IsLetter(more[0])) return true;
        return Regex.Matches(more, @"\p{L}{3,}").Select(m => m.Value).All(w => Says(goal, w)) || Regex.IsMatch(more, @"^(?:keyboard shortcut|button|link|tab|menu|page|by|with)\b", I);
    }

    public static void SelfTest()
    {
        int bad = 0, n = 0; void Is(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL proof: " + what); } }
        int id = 0; Node B(string name, string role = "button", string state = "", bool edit = false) => new() { Id = ++id, Role = role, Name = name, State = state, Interactive = true, Editable = edit }; Snap S(params Node[] l) => new() { App = "chrome", Title = "x", Nodes = [.. l] };
        var playing = S(B("Pause keyboard shortcut k")); var paused = S(B("Play (k)")); const string click = "click 12 (button \"Pause\") -> ok";
        Is(Against("I paused the video.", playing, click) != null, "paused, but still playing"); Is(Against("The video is paused.", paused, click) == null, "really paused"); Is(Against("Dark is playing.", paused, click) != null, "playing, but paused"); Is(Against("Dark is playing.", playing, click) == null, "really playing"); Is(Against("I could not get it paused.", playing, click) == null, "an honest no");
        Is(Against("Dark is playing.", S(B("Play S1 E1"), B("Play trailer")), click) == null, "a list of things to play is no player");
        Is(Offers("Pausieren (k)") == true && Offers("Reproducir (k)") == false && Offers("चलाएं") == false && Offers("Pause keyboard shortcut k") == true && Offers("Play S1 E1") == null && Offers("Pausenraum") == null, "player buttons in other languages");
        Is(Against("I sent the message to Ana.", S(B("Send")), "type 4 hello -> ok, field now holds the text\ndone -> x") == null, "typing may have sent it"); Is(Against("The message was sent.", S(B("Send")), "read -> text: hi") != null, "sent, but nothing was done"); Is(Against("The message has not been sent.", S(B("Send")), "") == null, "says itself that it was not");
        Is(Against("I turned on dark mode.", S(B("Dark mode", "checkbox", "[off]")), click) != null, "switch still off"); Is(Against("Dark mode is now on.", S(B("Dark mode", "checkbox", "[on]")), click) == null, "switch on");
        foreach (var (g, a, w) in new[] { ("how much is the kettle", "I found the price.", true), ("how much is the kettle", "The price is shown on the screen.", true), ("how much is the kettle", "The blue kettle costs $34.", false), ("how many seasons does it have", "It has one season.", false), ("how many seasons does it have", "The show page is open.", true), ("which book is cheapest", "Here is the answer.", true), ("which book is cheapest", "The cheapest is Dune.", false), ("what is the price", "The price is not shown on this page.", false), ("who wrote it", "The result is displayed.", true), ("work out 347 times 89", "I calculated it.", true), ("find out who wrote Dune", "I found that Frank Herbert wrote it: Dune, 1965", false), ("what time is it in Tokyo", "It is 4:05 am.", false) }) Is(Hollow(g, a) == w, $"\"{a}\" for \"{g}\"");
        Is(!Unseen("It costs 1,299.", "Price: 1299 rupees"), "figure seen"); Is(Unseen("It costs 1,399.", "Price: 1299 rupees"), "figure from nowhere"); Is(!Unseen("30,883", "= 30883"), "figure on the calculator");
        Is(Renamed(B("Pause"), B("Resume")), "button turned"); Is(!Renamed(B("Inbox 3"), B("Inbox 4")), "counter"); Is(!Renamed(B("Save"), B("Save changes")), "longer label"); Is(!Renamed(B("Mail"), B("")), "no name for a moment");
        Node from = B("From (2022)", "link"), scratch = B("From Scratch (2022)", "link"), dusk = B("From Dusk till Dawn (2014)", "link"), dark = B("Dark (2017)", "link"); Node[] shows = [from, scratch, dusk, dark];
        Is(Twin("play From season 2 episode 2", scratch, shows) == from, "From Scratch for From"); Is(Twin("play From season 2", from, shows) == null, "From itself"); Is(Twin("play From Scratch", scratch, shows) == null, "asked for by its full name"); Is(Twin("add the newest show to my list", scratch, shows) == null, "no name given");
        Is(!SameLabel("Delete", "Delete all", "delete the draft", false), "Delete all for Delete"); Is(SameLabel("Delete", "Delete all", "delete all drafts", false), "all was asked for"); Is(SameLabel("From", "From (2022)", "play From", false), "with a year"); Is(SameLabel("Season 2", "Season 2 The Return", "x", false), "numbered"); Is(SameLabel("Search", "Search products", "x", true), "a field"); Is(!SameLabel("Send", "Send feedback", "send it", false), "Send feedback for Send"); Is(SameLabel("Blue", "Blue Joni Mitchell", "play the second song on Blue by Joni Mitchell", false), "the rest was asked for");
        Is(Idle("done -> ok"), "nothing done"); Is(!Idle("click 4 -> ok"), "something done"); Is(Idle("click 4 -> FAILED: gone"), "only failures");
        Console.WriteLine($"claims and names {n - bad}/{n}");
    }
}

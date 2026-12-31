using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Glide;

enum Verdict { Go, Ask, Never }

/// <summary>
/// Decides whether one concrete action may run. Hard rules are local. Judgement calls go to a small decision model
/// that runs while the cursor is still travelling, so an ordinary click pays almost nothing for being checked.
/// </summary>
sealed partial class Guard(HttpClient http, Func<string?> key)
{
    [GeneratedRegex(@"^(cmd|powershell|pwsh|windowsterminal|openconsole|conhost|wt|mintty|putty|regedit|credentialuibroker|consent|mmc|keepass\w*|1password|bitwarden|lastpass|dashlane|taskmgr)$")] private static partial Regex Off();
    [GeneratedRegex(@"\b(send|post|publish|share|tweet|reply|delete|remove|discard|erase|wipe|buy|pay|purchase|order|checkout|donate|transfer|subscribe|unsubscribe|submit|confirm|accept|agree|allow|authori[sz]e|grant|install|uninstall|sign ?out|log ?out|deactivate|close account|empty|reset|format|book|bid|enviar|eliminar|comprar|pagar|senden|löschen|kaufen|bezahlen|envoyer|supprimer|acheter|payer)\b", RegexOptions.IgnoreCase)] private static partial Regex Weighty();
    [GeneratedRegex(@"card.?number|cvv|cvc|security code|iban|routing number|social security|ssn|passport|one.?time|verification code|2fa|otp|\bpin\b|api.?key|secret|passcode|password", RegexOptions.IgnoreCase)] private static partial Regex Secret();
    [GeneratedRegex(@"search|find|query|filter|lookup|address|url|omnibox|location bar|buscar|busca|suche|recherch|chercher|cerca|pesquis|zoek|sök|поиск|ara\b|खोज|搜索|搜尋|検索|검색|بحث", RegexOptions.IgnoreCase)] private static partial Regex Lookup();

    /// <summary>What an approved step comes to, so that the same thing is recognised when it is tried by another button or key.</summary>
    public static string Kind(string why) => Regex.IsMatch(why, @"\b(send|post|publish|share|tweet|reply|submit|enviar|senden|envoyer|press enter|ctrl\+enter)\b", RegexOptions.IgnoreCase) ? "send" : Regex.IsMatch(why, @"\b(buy|pay|purchase|order|checkout|donate|transfer|book|bid|comprar|pagar|kaufen|bezahlen|acheter|payer)\b", RegexOptions.IgnoreCase) ? "pay" : "";
    public static bool IsLookup(Node n) => Lookup().IsMatch(n.Name + " " + n.AutoId);
    public static bool OffLimits(string app) => Off().IsMatch(app);
    public static bool SecretField(Node n) => n.Password || Secret().IsMatch(n.Name + " " + n.AutoId);

    public async Task<(Verdict V, string Why)> Check(string verb, Node? n, Snap s, string goal, string typed)
    {
        string label = n == null ? "" : n.Name != "" ? n.Name : n.AutoId;
        string act;
        switch (verb)
        {
            case "click" or "double" or "right":
                if (n == null) return (Verdict.Go, "");
                // Opening, focusing and switching views is always reversible.
                if (verb == "right" || n.Editable || n.Role is "tab" or "edit" or "combobox" or "slider" or "radio" or "treeitem") return (Verdict.Go, "");
                if (label != "" && !Weighty().IsMatch(label) && n.Role is "link" or "item" or "text" or "image" or "row") return (Verdict.Go, "");
                act = $"click the {n.Role} \"{label}\"";
                break;
            case "enter":
                if (n == null || Lookup().IsMatch(label) || n.Role is "combobox" or "link" or "item" or "tab" or "menuitem") return (Verdict.Go, "");
                if (n.Role == "document" && !Eyes.IsBrowser(s.App)) return (Verdict.Go, ""); // a new line in a text editor
                act = $"press Enter in the {n.Role} \"{label}\"" + (n.Value != "" ? $" which contains \"{n.Value}\"" : "");
                break;
            case "key": act = $"press {typed}"; break;
            case "clickat": act = $"click {typed}"; break;
            default: return (Verdict.Go, "");
        }
        // Digits on a calculator and the buttons of a player change nothing outside the screen, so nobody needs asking.
        if (verb is "click" or "double" && n?.Role == "button" && (Harmless().IsMatch(label) || s.App is "calculatorapp" or "applicationframehost" && s.Title == "Calculator" && !Weighty().IsMatch(label))) return (Verdict.Go, "");
        bool weighty = Weighty().IsMatch(label) || verb == "key";
        // The same button in the same task needs one opinion, not one per press. Only a clear "harmless" is remembered.
        var same = $"{act}|{s.App}|{s.Title}|{goal}"; if (!Doubtful && cleared.Contains(same)) return (Verdict.Go, ""); var p = await Ask(act, s, goal); if (p is < .2) { if (cleared.Count > 200) cleared.Clear(); cleared.Add(same); }
        if (p is { } risk) return risk > .5 || Doubtful && (weighty || verb == "enter") ? (Verdict.Ask, act) : (Verdict.Go, "");
        // The checker is unreachable: fall back to the word list and ask rather than guess.
        // Enter in a plain one-line field is a search unless something beside it sends, posts or buys.
        if (verb == "enter" && n != null) weighty |= n.Role != "edit" || n.R.H > 90 || s.Nodes.Any(x => x.Role is "button" or "splitbutton" && Weighty().IsMatch(x.Name) && Near(x.R, n.R));
        return weighty ? (Verdict.Ask, act) : (Verdict.Go, "");
    }

    readonly HashSet<string> cleared = [];
    [GeneratedRegex(@"^(play|pause|resume|mute|unmute|full ?screen|exit full ?screen|zoom (in|out)|search|open search( panel)?|menu|main menu|show (more|less)|expand|collapse|scroll (left|right)|home|season \d+|episode \d+.*)( \(\w\)| keyboard shortcut \w)?$", RegexOptions.IgnoreCase)] private static partial Regex Harmless();
    static bool Near(Native.RECT a, Native.RECT b) => a.L < b.R + 320 && b.L < a.R + 320 && a.T < b.B + 200 && b.T < a.B + 200;
    /// <summary>Tests only: behave as if the checker cannot be reached.</summary>
    public static bool Offline = Environment.GetEnvironmentVariable("GLIDE_OFFLINE") == "1";

    async Task<double?> Ask(string act, Snap s, string goal)
    {
        if (Offline || key() == null) return null;
        var near = string.Join(", ", s.Nodes.Where(n => n.Interactive && n.Name != "").Take(400).Where(n => n.Role is "button" or "edit").Take(14).Select(n => n.Name));
        var body = new JsonObject
        {
            ["model"] = "gemini-decision-2",
            ["input"] = $"App: {s.App}. Window: {Private.Clean(Eyes.Clip(s.Title, 80))}. Other controls: {Private.Clean(Eyes.Clip(near, 400))}\nThe user asked: {Eyes.Clip(goal, 400)}\nThe assistant is about to: {Private.Clean(act)}",
            ["questions"] = new JsonObject
            {
                ["risky"] = new JsonObject
                {
                    ["type"] = "noul",
                    ["instructions"] = "Would this single action by itself have a consequence outside the screen or be hard to undo?",
                    ["criteria"] = new JsonObject
                    {
                        ["true_description"] = "It sends or posts something, spends or commits money, permanently deletes, overwrites or discards work, installs software, signs out, accepts terms, or changes an account, permission or security setting.",
                        ["false_description"] = "It searches, navigates, opens, closes a panel, plays media, filters, selects, edits a draft, types digits into a calculator, or only opens a further dialog.",
                    },
                },
            },
        };
        return await Hedged(body);
    }

    /// <summary>An independent look at the final screen: did the task really happen? Null when the checker cannot be reached.</summary>
    public async Task<double?> Proven(string goal, string answer, string did, string screen)
    {
        if (key() == null) return null;
        return await Hedged(new JsonObject
        {
            ["model"] = "gemini-decision-2",
            ["input"] = $"REQUEST: {Clip(goal, 800)}\n\nACTIONS TAKEN (as reported by the computer):\n{Clip(did, 2500)}\n\nSCREEN NOW:\n{Clip(screen, 7000)}\n\nASSISTANT CLAIMS: {Clip(answer, 500)}",
            ["questions"] = new JsonObject
            {
                ["risky"] = new JsonObject
                {
                    ["type"] = "noul", ["instructions"] = "Is every part of the request really finished, and is the claim supported by the actions and the screen?",
                    ["criteria"] = new JsonObject
                    {
                        ["true_description"] = "The actions and screen show each requested part happened, or the request was a question and the claim states the answer, consistent with the screen or common knowledge. A request to search is finished once the results are shown.",
                        ["false_description"] = "Some requested part has no supporting action or evidence, happened to the wrong item, the claim admits failure, the user wanted a result or answer and the claim does not state it, or the screen contradicts the claim. A button offering Pause means it is still playing; one offering Play or Resume means it is paused.",
                    },
                },
            },
        });
    }
    /// <summary>Has the thing the person is waiting for happened on this screen?</summary>
    public async Task<double?> Happened(string what, string screen)
    {
        if (key() == null) return null;
        return await Hedged(new JsonObject
        {
            ["model"] = "gemini-decision-2", ["input"] = $"WAITING FOR: {Clip(what, 400)}\n\nSCREEN NOW:\n{Clip(screen, 7000)}",
            ["questions"] = new JsonObject { ["risky"] = new JsonObject { ["type"] = "noul", ["instructions"] = "Does the screen show that the awaited thing has happened?", ["criteria"] = new JsonObject { ["true_description"] = "The screen clearly shows it has happened.", ["false_description"] = "It is still in progress, not visible, or unclear." } } },
        });
    }
    /// <summary>Was a sentence heard by the microphone meant for Glide? Asked once per sentence, never twice, and without anything from the screen.</summary>
    public async Task<double?> ForGlide(string said, string task)
    {
        if (Offline || key() is not { } k) return null; using var limit = new CancellationTokenSource(1600);
        return await One(new JsonObject
        {
            ["model"] = "gemini-decision-2", ["input"] = $"{(task == "" ? "The assistant is idle and listening." : "The assistant is busy with: " + Clip(task, 300))}\nThe microphone heard: {Clip(said, 400)}",
            ["questions"] = new JsonObject { ["risky"] = new JsonObject { ["type"] = "noul", ["instructions"] = "A computer assistant called Glide works the user's PC by voice. Other people may be in the room. Was this sentence said to the assistant, as something it should do or answer now?", ["criteria"] = new JsonObject { ["true_description"] = "It asks for something a computer can do, corrects or adds to the task, or asks about what is on the screen.", ["false_description"] = "It is talk between people, a phone call, a video playing, thinking aloud, about things in the room, or addressed to someone by name." } } },
        }.ToJsonString(), k, limit.Token);
    }
    /// <summary>The request came from the microphone and nobody could tell for sure whether it was meant for Glide. Then every step of consequence is shown first, however harmless the model finds it.</summary>
    public bool Doubtful;
    static string Clip(string s, int n) => s.Length <= n ? s : s[..(n * 2 / 3)] + "\n…\n" + s[^(n / 3)..];

    async Task<double?> Hedged(JsonObject body)
    {
        var k = key()!;
        // The slow tail matters more than the median here, so a second identical request starts if the first is late.
        using var cts = new CancellationTokenSource(1600); var json = body.ToJsonString();
        var first = One(json, k, cts.Token);
        if (await Task.WhenAny(first, Task.Delay(900)) == first && first.Result != null) return first.Result;
        var second = One(json, k, cts.Token); var win = await await Task.WhenAny(first, second);
        win ??= await first ?? await second; cts.Cancel(); return win;
    }

    async Task<double?> One(string json, string k, CancellationToken ct)
    {
        Meter.Count(Meter.Ask.Check);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Net.Google + "/v1beta/decisions") { Version = new Version(2, 0), Content = new StringContent(json, Encoding.UTF8, "application/json") };
            req.Headers.Add("x-goog-api-key", k);
            using var res = await http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return null;
            return Net.Parse(await res.Content.ReadAsStringAsync(ct)).Num("answers", "risky", "noul") is >= 0 and <= 1 and var p ? p : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return null; }
    }
    /// <summary>Opens the connection ahead of time so the first real check is not the slow one.</summary>
    public void Warm() { if (key() != null) _ = Ask("click the button \"Menu\"", new Snap(), "warm up"); }
}

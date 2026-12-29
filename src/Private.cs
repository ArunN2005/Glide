using System.Text.RegularExpressions;

namespace Glide;

/// <summary>Everything read from the screen passes through here before it leaves the PC. What the person says to Glide is theirs to share and is not touched.</summary>
static partial class Private
{
    const string Words = @"pass(?:word|code|phrase|wd)s?|pwd|m?pin|upi pin|cvv2?|cvc|otp|one.?time code|verification code|security code|secret(?: key)?|api.?key|access.?token|private.?key|recovery (?:code|phrase|key)|seed phrase|contraseña|passwort|mot de passe|senha|पासवर्ड";
    // "password: x", "password is x"
    [GeneratedRegex(@"(?<k>(?<![\p{L}])(?:" + Words + @")(?![\p{L}])[^\r\n:=""]{0,24}?(?:\s*[:=]\s*|\s+(?:is|are|-|–|->)\s+))(?<v>[^\s""][^\r\n""]*)", RegexOptions.IgnoreCase)] private static partial Regex Told();
    // "password hunter22", or the value alone on the next line
    [GeneratedRegex(@"(?<k>(?<![\p{L}])(?:" + Words + @")(?![\p{L}])[^\r\n""]{0,24}?(?:[ \t]+|[ \t]*[\r\n]+[ \t]*))(?<v>(?=[^\s""]*[\d@#$%^&!])(?!\*focus)[^\s""]{4,})", RegexOptions.IgnoreCase)] private static partial Regex Beside();
    [GeneratedRegex(@"(?<![\d.,])(?:\d[ -]?){13,19}(?![\d.,])")] private static partial Regex Card();
    [GeneratedRegex(@"\b(?:sk-|ghp_|gho_|xox[bap]-|AKIA|AIza)[\w-]{12,}|-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*")] private static partial Regex Token();
    const string Gone = "[hidden]";

    public static string Clean(string s)
    {
        if (s.Length < 5) return s;
        s = Told().Replace(s, m => m.Groups["k"].Value + Gone);
        s = Beside().Replace(s, m => m.Groups["v"].Value.StartsWith(Gone) ? m.Value : m.Groups["k"].Value + Gone);
        s = Token().Replace(s, Gone);
        return Card().Replace(s, m => Luhn(m.Value) ? Gone + (char.IsWhiteSpace(m.Value[^1]) ? " " : "") : m.Value);
    }
    public static bool Holds(string s) => Clean(s) != s;

    static bool Luhn(string s)
    {
        int sum = 0; bool twice = false;
        for (int i = s.Length - 1; i >= 0; i--) { if (!char.IsAsciiDigit(s[i])) continue; int d = s[i] - '0'; if (twice && (d *= 2) > 9) d -= 9; sum += d; twice = !twice; }
        return sum % 10 == 0;
    }

    public static void SelfTest()
    {
        (string In, bool Hide)[] cases = [
            ("Password: Blue$ky9", true), ("sign on password is tiger", true), ("txn password\r\nAb12cd!", true), ("wifi pwd hunter22", true), ("PIN 4821", true), ("card 4111 1111 1111 1111 ok", true), ("key AIzaSyA1234567890abcdef", true),
            ("14 button \"Forgot password?\"", false), ("15 edit \"Password\" (password) *focus", false), ("Reset your password in Settings", false), ("16 link \"Pin 2 items\"", false), ("Shopping list 12 eggs", false), ("Order 1234 5678 9012 3456", false), ("Spinning 2024", false)];
        int bad = 0; foreach (var (t, h) in cases) if (Holds(t) != h) { bad++; Console.WriteLine($"FAIL privacy: \"{t}\" -> \"{Clean(t)}\""); }
        var apps = new Apps(); Node B(int id, string role, string name) => new() { Id = id, Role = role, Name = name, Interactive = true };
        var web = new Snap { App = "chrome", Title = "Player", Nodes = [B(5, "button", "Pause (k)"), B(6, "button", "Home"), B(7, "link", "Details"), B(8, "button", "Details"), B(9, "button", "Delete all")] };
        (string Say, string? Do)[] quick = [
            ("open Calculator", "open Calculator"), ("Hey Glide, can you open the calculator please", "open Calculator"), ("launch chrome.", "open Google Chrome"), ("go to wikipedia.org", "go wikipedia.org"), ("open https://github.com/explore", "go https://github.com/explore"),
            ("scroll down", "scroll down"), ("Scroll up a bit", "scroll up"), ("pause", "pause"), ("pause the video", "pause"), ("click Home", "click 6"), ("go back", "key alt+left"), ("refresh the page", "key f5"), ("press delete all", "click 9"),
            ("open 4 tabs", "tabs 4"), ("open four new tabs", "tabs 4"), ("open a couple of tabs in chrome", "tabs 2"), ("open 2 tabs side to side", "side new | new"), ("open two tabs side by side please", "side new | new"), ("open 3 tabs next to each other", "side new | new | new"), ("open a new tab", "key ctrl+t"),
            ("next tab", "tab next"), ("go to the last tab", "tab last"), ("switch to tab 3", "tab 3"), ("go to the second tab", "tab 2"), ("close this tab", "close this"),
            // These must all go to the model.
            ("open 4 tabs of youtube", null), ("open youtube and wikipedia side by side", "side youtube.com | wikipedia.org"), ("open my tabs", null), ("open 500 tabs", null), ("open 9 tabs side by side", null), ("close all tabs", null), ("close the youtube tab", "close \"youtube\""), ("open some tabs", null),
            ("open Calculator and work out 5 times 5", null), ("open the third result", null), ("open my latest email", null), ("click Details", null), ("pause after this episode", null), ("play Dark", null), ("how do I scroll down?", null), ("scroll down until you see prices", null),
            ("open powershell", null), ("open Calculator then close it", null), ("don't open Calculator", null), ("go to the settings of this site", null), ("click Home and then Details", null), ("mute", null), ("back up my files", null), ("never pause the video", null)];
        int off = 0; foreach (var (say, want) in quick) { var got = Quick.For(say, web, apps)?.Lines; if (!string.Equals(got, want, StringComparison.OrdinalIgnoreCase)) { off++; Console.WriteLine($"FAIL instant: \"{say}\" -> {got ?? "model"}, expected {want ?? "model"}"); } }
        Console.WriteLine($"instant commands {quick.Length - off}/{quick.Length}");
        Console.WriteLine($"privacy filter {cases.Length - bad}/{cases.Length}");
        foreach (var (a, n) in new[] { ("type 3 One\nTwo\n\nclick it all away\nenter", 2), ("type 3 a b\nclick 4\ndone ok", 3), ("type 3 Rain\nOpen skies\nenter the night\ntype 5 x", 2) })
        { var got = Hands.Split(a); if (got.Count != n) { Console.WriteLine($"FAIL split {got.Count}: {string.Join(" | ", got).Replace("\n", "\\n")}"); } else Console.WriteLine("split ok"); }
    }
}

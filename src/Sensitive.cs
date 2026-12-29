using System.Text.RegularExpressions;

namespace Glide;

/// <summary>
/// Windows Glide leaves completely alone: banking, payments, government identity, password managers, and files named after them.
/// Nothing in them is read, sent, remembered or clicked. A web page is judged by its address, not by words in a headline.
/// </summary>
static partial class Sensitive
{
    [GeneratedRegex(@"(^|\.)((net|e|i|m|online|mobile|internet|retail|corp)?bank(ing)?[a-z0-9-]*|[a-z0-9-]*bank)\.[a-z.]+$|(^|\.)(hdfc|icici|axis|kotak|sbi|onlinesbi|sbicard|pnb|canara|unionbankofindia|idfcfirst|indusind|yesbank|rbl|federal|hsbc|citi|chase|wellsfargo|capitalone|barclays|natwest|santander|revolut|monzo|wise|n26|paypal|venmo|cash\.app|paytm|phonepe|bhimupi|razorpay|cred|zerodha|groww|upstox|coinbase|binance|robinhood|fidelity|schwab)(bank|card|online)?\.[a-z.]+$", RegexOptions.IgnoreCase)] private static partial Regex Money();
    [GeneratedRegex(@"(^|\.)(gov|nic|mil)(\.[a-z]{2})?$|(^|\.)(gov|nic|gob|gouv|gc)\.[a-z]{2,3}$|(^|\.)(uidai|digilocker|epfindia|irs|umang)\.", RegexOptions.IgnoreCase)] private static partial Regex State();
    [GeneratedRegex(@"^(chrome|edge|brave|about):(//)?(password-manager|settings/(passwords|payments|autofill)|wallet|logins)|(^|\.)(passwords\.google|1password|bitwarden|lastpass|dashlane|keepersecurity|nordpass)\.|^pay\.google\.", RegexOptions.IgnoreCase)] private static partial Regex Vault();
    [GeneratedRegex(@"(?<![\p{L}])(aad?h?aar|e-?aadhaar|passport|pan ?card|voter ?id|driving licen[cs]e|social security|passwords?|pass ?codes?|pins?|recovery (codes?|key|phrase)|seed phrase|private ?key|credentials|bank(ing)? (details?|statement|account|passbook|info\w*)|account statement|net ?banking|upi pin|card (details|numbers?)|cvv|tax return|form ?16|itr)(?![\p{L}])", RegexOptions.IgnoreCase)] private static partial Regex FileName();
    [GeneratedRegex(@"(?<![\p{L}])(net ?banking|internet banking|mobile banking|password manager|authenticator|phonepe|paytm|google pay|paypal|digilocker|m?aadhaar)(?![\p{L}])", RegexOptions.IgnoreCase)] private static partial Regex AppName();

    public static string Host(string url)
    {
        url = Regex.Replace(url.Trim(), @"^[a-z][a-z0-9+.-]*://", "", RegexOptions.IgnoreCase); int cut = url.IndexOfAny(['/', '?', '#', ' ']); if (cut >= 0) url = url[..cut];
        int at = url.LastIndexOf('@'); if (at >= 0) url = url[(at + 1)..]; int port = url.LastIndexOf(':'); if (port > 0) url = url[..port]; return url.TrimEnd('.').ToLowerInvariant();
    }
    public static bool Page(string url) { if (url == "") return false; var h = Host(url); return Vault().IsMatch(url) || Vault().IsMatch(h) || h.Contains('.') && (Money().IsMatch(h) || State().IsMatch(h)); }
    public static bool Window(string app, string title, string url)
    {
        if (Eyes.IsBrowser(app)) return Page(url) || Vault().IsMatch(title) || url == "" && AppName().IsMatch(title);
        // An open file is named in the title; "How to change a password.pdf" being skipped costs little, reading a password list costs a lot.
        return AppName().IsMatch(title) || FileName().IsMatch(title);
    }
    public static bool File(string name) => FileName().IsMatch(name);
    public const string Why = "This looks like a banking, government or password page, so I haven't read it and I'll leave it to you.";

    public static void SelfTest()
    {
        (string App, string Title, string Url, bool Hide)[] c = [
            ("chrome", "Home", "netbanking.hdfcbank.com/netbanking", true), ("chrome", "x", "https://www.onlinesbi.sbi/", true), ("msedge", "x", "myaadhaar.uidai.gov.in/login", true), ("chrome", "x", "www.incometax.gov.in", true), ("chrome", "x", "www.gov.uk/renew", true), ("chrome", "x", "www.paypal.com/signin", true), ("chrome", "x", "chrome://password-manager/passwords", true), ("chrome", "x", "retail.axisbank.co.in", true), ("chrome", "x", "irs.gov/refunds", true), ("chrome", "x", "vault.bitwarden.com", true),
            ("notepad", "bank details.txt - Notepad", "", true), ("notepad", "*Passwords - Notepad", "", true), ("acrord32", "Aadhaar_card.pdf - Reader", "", true), ("excel", "bank statement march.xlsx - Excel", "", true), ("phonelink", "PhonePe", "", true),
            ("chrome", "HDFC Bank results beat estimates - News", "www.reuters.com/markets/hdfc", false), ("chrome", "Blood bank near me", "www.google.com/search?q=blood+bank", false), ("chrome", "YouTube", "www.youtube.com/watch?v=1", false), ("mspaint", "Untitled - Paint", "", false), ("chrome", "Wikipedia", "en.wikipedia.org/wiki/Bank", false), ("chrome", "Human Benchmark", "humanbenchmark.com/tests/reactiontime", false), ("winword", "Holiday plan.docx - Word", "", false), ("chrome", "x", "github.com/walid/bank", false), ("spotify", "Pinball Wizard", "", false), ("chrome", "Snowbank forum", "forum.example.com/snowbank", false), ("chrome", "x", "127.0.0.1:8791/films.html", false)];
        int bad = 0; foreach (var (a, t, u, h) in c) if (Window(a, t, u) != h) { bad++; Console.WriteLine($"FAIL sensitive: {a} \"{t}\" {u} -> {!h}"); }
        Console.WriteLine($"private windows {c.Length - bad}/{c.Length}");
    }
}

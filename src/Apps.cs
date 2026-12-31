using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Glide;

sealed record AppEntry(string Name, string Id, string Exe) { public bool Blocked => Regex.IsMatch(Name, @"(?i)\b(terminal|powershell|command prompt|registry|uninstall|recovery|cmd|bash|wsl|ubuntu)\b"); }

/// <summary>Everything in the Start menu, including Store apps, matched on this PC so no model round trip is needed.</summary>
sealed class Apps
{
    readonly Task<List<AppEntry>> list;
    public Apps()
    {
        var t = new TaskCompletionSource<List<AppEntry>>(); list = t.Task;
        var th = new Thread(() => { try { t.SetResult(Read()); } catch (Exception) { t.SetResult([]); } }) { IsBackground = true }; th.TrySetApartmentState(ApartmentState.STA); th.Start();
    }
    static List<AppEntry> Read()
    {
        var l = new List<AppEntry>(); dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = i.Name, id = i.Path; if (Regex.IsMatch(name, @"(?i)uninstall|readme|release notes|website|documentation")) continue;
            l.Add(new(name, id, Regex.Match(id, @"([^\\]+)\.exe$", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value.ToLowerInvariant() : ""));
        }
        Marshal.FinalReleaseComObject(shell); return l;
    }
    static readonly Dictionary<string, string> Also = new(StringComparer.OrdinalIgnoreCase) { ["edge"] = "Microsoft Edge", ["chrome"] = "Google Chrome", ["vs code"] = "Visual Studio Code", ["vscode"] = "Visual Studio Code", ["explorer"] = "File Explorer", ["files"] = "File Explorer", ["word"] = "Word", ["calc"] = "Calculator" };
    static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
    /// <summary>Only a full name or a well-known short one, for acting without asking the model.</summary>
    public AppEntry? Exact(string q) { q = q.Trim(); if (Also.TryGetValue(q, out var a)) q = a; var n = Norm(q); return n == "" ? null : list.Result.FirstOrDefault(e => Norm(e.Name) == n); }
    public AppEntry? Match(string q)
    {
        q = Regex.Replace(q.Trim().Trim('"'), @"(?i)^(new|the)\s+|\s+(app|window)$", ""); if (Also.TryGetValue(q, out var a)) q = a; var n = Norm(q); if (n == "") return null;
        AppEntry? best = null; int top = 0;
        foreach (var e in list.Result)
        {
            var m = Norm(e.Name);
            int s = m == n ? 1000 : m.StartsWith(n + " ") ? 800 : (" " + m + " ").Contains(" " + n + " ") ? 650 : n.Split(' ').All(w => m.Contains(w)) ? 400 : n.StartsWith(m + " ") ? 300 : 0;
            if (s > 0) s -= Math.Min(90, m.Length); if (s > top) { top = s; best = e; }
        }
        return best;
    }
    public bool IsWindowOf(AppEntry a, IntPtr h)
    {
        var exe = Native.App(h); if (exe == "" || h == IntPtr.Zero) return false;
        if (a.Name == "File Explorer") return Native.Class(h) == "CabinetWClass";
        if (a.Exe != "" && exe == a.Exe) return true;
        if (a.Name is "Microsoft Edge" && exe == "msedge" || a.Name is "Google Chrome" && exe == "chrome") return true;
        var t = Native.Title(h); var m = Norm(a.Name).Replace(" ", "");
        return t == a.Name || t.EndsWith("- " + a.Name) || exe == m || exe == m + "app";
    }
    public void Launch(AppEntry a) => Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + a.Id) { UseShellExecute = false })?.Dispose();
    /// <summary>The browser Windows opens links with.</summary>
    public static string Usual()
    {
        var id = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId", null) as string ?? "";
        return id.StartsWith("Chrome") ? "chrome" : id.StartsWith("Firefox") ? "firefox" : id.StartsWith("Brave") ? "brave" : id.StartsWith("Vivaldi") ? "vivaldi" : "msedge";
    }
    public void Browse(string url, string exe)
    {
        if (exe != "" && Registry.GetValue($@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}.exe", "", null) is string p && File.Exists(p.Trim('"')))
        { var i = new ProcessStartInfo(p.Trim('"')) { UseShellExecute = false }; if (url != "") i.ArgumentList.Add(url); Process.Start(i)?.Dispose(); }
        else if (url != "") Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }
}

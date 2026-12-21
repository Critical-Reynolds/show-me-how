using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ShowMeHow;

/// <summary>The app or game window the user is working in: its title and the program behind it.</summary>
public sealed record AppInfo(string Title, string Exe, string Product, string Description, string Company, string Version)
{
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "iexplore", "librewolf", "waterfox", "chromium" };

    // Programs that run many different apps, so the window title says more than the program does.
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
        { "applicationframehost", "javaw", "java", "python", "pythonw" };

    private static readonly Regex Separator = new(@"\s+[-–—|]\s+");
    private static readonly Regex BrowserProfile = new(@"^(personal|work|guest|inprivate|profile\s*\d*)$", RegexOptions.IgnoreCase);

    public bool IsBrowser => Browsers.Contains(Exe);

    /// <summary>
    /// How this window is recognised next time: the program ("exe:blender"), or for browsers and app hosts the site
    /// or app named in the title ("site:youtube", "title:calculator").
    /// </summary>
    public string Key
    {
        get
        {
            if (!IsBrowser && !Hosts.Contains(Exe)) return "exe:" + Exe.ToLowerInvariant();
            var name = TitleName();
            var slug = MemoryStore.Slug(Regex.Replace(name, @"\bv?\d+(\.\d+)*\b", ""));
            return slug.Length == 0 ? "exe:" + Exe.ToLowerInvariant() : (IsBrowser ? "site:" : "title:") + slug;
        }
    }

    /// <summary>The site (for a browser) or app name in the window title.</summary>
    private string TitleName()
    {
        var parts = Separator.Split(Title).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (!IsBrowser) return parts.FirstOrDefault() ?? "";
        if (parts.Count > 1) parts.RemoveAt(parts.Count - 1);                                    // "… - Google Chrome"
        if (parts.Count > 1 && BrowserProfile.IsMatch(parts[^1])) parts.RemoveAt(parts.Count - 1); // "… - Personal - Microsoft Edge"
        return parts.LastOrDefault() ?? "";
    }

    /// <summary>A short name to show the user before Claude has named the app.</summary>
    public string ShortName
    {
        get
        {
            if (IsBrowser || Hosts.Contains(Exe)) return TitleName() is { Length: > 0 } t ? t : Exe;
            if (Product.Length is > 0 and < 40 && !Regex.IsMatch(Product, @"Windows|Java|UnrealGame|Unity|Electron", RegexOptions.IgnoreCase))
                return Product;
            if (Description.Length is > 0 and < 40 && !Description.Contains("Windows", StringComparison.OrdinalIgnoreCase))
                return Description;
            var first = Separator.Split(Title).FirstOrDefault()?.Trim() ?? "";
            return first.Length is > 0 and < 40 ? first : Exe;
        }
    }

    /// <summary>One line for Claude's prompt.</summary>
    public string Describe()
    {
        var about = new List<string>();
        if (Product.Length > 0) about.Add($"product \"{Product}\"");
        if (Description.Length > 0 && !Description.Equals(Product, StringComparison.OrdinalIgnoreCase)) about.Add($"\"{Description}\"");
        if (Company.Length > 0) about.Add("by " + Company);
        if (Version.Length > 0) about.Add("version " + Version);
        var title = Title.Length > 0 ? $"window titled \"{Trim(Title, 140)}\"" : "an untitled window";
        return $"{title}, from the program {Exe}.exe" + (about.Count > 0 ? $" ({string.Join(", ", about)})" : "");
    }

    internal static string Trim(string s, int max) => s.Length > max ? s[..max] + "…" : s;
}

/// <summary>Finds which app or game is in front, by asking Windows for the foreground window and its program.</summary>
public static class AppDetector
{
    // Parts of Windows itself (taskbar, desktop, Start, task switcher): not an app the user is learning.
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "NotifyIconOverflowWindow",
        "Windows.UI.Core.CoreWindow", "TaskListThumbnailWnd", "MultitaskingViewFrame", "XamlExplorerHostIslandWindow",
        "TopLevelWindowForOverflowXamlIsland", "ForegroundStaging",
    };

    /// <summary>The window in front, or null if it's Show Me How itself or part of the Windows shell.</summary>
    public static AppInfo? Foreground()
    {
        try
        {
            return FromWindow(GetForegroundWindow());
        }
        catch (Exception ex)
        {
            Tutor.Log("app detect: " + ex.Message);
            return null;
        }
    }

    public static AppInfo? FromWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return null;
        if (ShellClasses.Contains(ClassName(hwnd))) return null;

        string title = WindowText(hwnd);
        string? path = ImagePath(pid);
        string exe = path != null ? System.IO.Path.GetFileNameWithoutExtension(path) : ProcessName(pid);
        if (exe.Length == 0) return null;
        if (exe.Equals("explorer", StringComparison.OrdinalIgnoreCase) && title.Length == 0) return null;

        string product = "", desc = "", company = "", version = "";
        if (path != null)
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(path);
                product = Clean(v.ProductName, 80);
                desc = Clean(v.FileDescription, 80);
                company = Clean(v.CompanyName, 60);
                version = Clean(v.ProductVersion, 30);
            }
            catch { /* no version resource */ }
        }
        return new AppInfo(title, exe, product, desc, company, version);
    }

    private static string Clean(string? s, int max) =>
        AppInfo.Trim(Regex.Replace(s ?? "", @"[\x00-\x1f]", " ").Trim(), max);

    private static string WindowText(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString().Trim();
    }

    private static string ClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassNameW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string? ImagePath(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static string ProcessName(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return ""; }
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hWnd, StringBuilder name, int max);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
}

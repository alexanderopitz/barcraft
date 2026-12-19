using System.Diagnostics;

namespace Barcraft.Core;

/// <summary>Starts programs, files, folders, URLs and Store apps.</summary>
public static class Launcher
{
    public static bool Start(string target, string arguments = "", bool asAdmin = false)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Environment.ExpandEnvironmentVariables(target),
                Arguments = arguments ?? "",
                UseShellExecute = true,
            };
            string? dir = ResolvePath(target);
            if (dir != null && File.Exists(dir)) psi.WorkingDirectory = Path.GetDirectoryName(dir) ?? "";
            if (asAdmin) psi.Verb = "runas";
            Process.Start(psi);
            return true;
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            return false; // the user said no to the admin prompt
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Opens Explorer with the target selected.</summary>
    public static void ShowInFolder(string target)
    {
        string? path = ResolvePath(target);
        if (path == null) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch { }
    }

    /// <summary>Full path for a file, folder or bare program name (searched in PATH and App Paths),
    /// or null for URLs, Store apps and unknown names.</summary>
    public static string? ResolvePath(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return null;
        string t = Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
        if (t.Contains("://") || t.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || t.StartsWith("ms-", StringComparison.OrdinalIgnoreCase))
            return null;
        if (Path.IsPathRooted(t)) return File.Exists(t) || Directory.Exists(t) ? t : null;

        foreach (string dir in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.SystemDirectory }
                     .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)))
        {
            try
            {
                string p = Path.Combine(dir.Trim(), t);
                if (File.Exists(p)) return p;
                if (!Path.HasExtension(t) && File.Exists(p + ".exe")) return p + ".exe";
            }
            catch { }
        }
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + (Path.HasExtension(t) ? t : t + ".exe"));
            if (key?.GetValue(null) is string ap && File.Exists(ap.Trim('"'))) return ap.Trim('"');
        }
        catch { }
        return null;
    }

    public static string DisplayNameFor(string path)
    {
        try
        {
            string? full = ResolvePath(path);
            if (full != null && File.Exists(full) && full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                string? desc = FileVersionInfo.GetVersionInfo(full).FileDescription;
                if (!string.IsNullOrWhiteSpace(desc)) return desc.Trim();
            }
            string name = Path.GetFileNameWithoutExtension(full ?? path);
            return string.IsNullOrEmpty(name) ? path : name;
        }
        catch { return path; }
    }

    public static void OpenStartMenu() => Native.PressKeys(Native.VK_LWIN);
    public static void OpenNotificationCenter() => Native.PressKeys(Native.VK_LWIN, Native.VK_N);
    public static void OpenTaskManager() => Start("taskmgr.exe");
    public static void ShowDesktop() => Native.PressKeys(Native.VK_LWIN, Native.VK_D);
}

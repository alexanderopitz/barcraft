using Microsoft.Win32;

namespace Barcraft.Core;

/// <summary>Start Barcraft with Windows (per user, through the Run key).</summary>
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "Barcraft";

    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string v && v.Length > 0;
            }
            catch { return false; }
        }
        set
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) key.SetValue(ValueName, Command);
                else key.DeleteValue(ValueName, false);
            }
            catch { }
        }
    }

    /// <summary>Points an existing entry at the current exe (after moving or reinstalling).</summary>
    public static void Repair()
    {
        if (IsEnabled) IsEnabled = true;
    }
}

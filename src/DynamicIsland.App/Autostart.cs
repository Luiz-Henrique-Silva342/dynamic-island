using Microsoft.Win32;

namespace DynamicIsland.App;

/// <summary>Iniciar com o Windows, só para este usuário.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Onde o Gerenciador de Tarefas anota os programas que a pessoa desativou por lá.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "DynamicIsland";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            var isRegistered = string.Equals(run?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);

            // O primeiro byte ímpar quer dizer "desativado".
            var isBlocked = approved?.GetValue(ValueName) is byte[] and [var first, ..] && first % 2 == 1;
            return isRegistered && !isBlocked;
        }
    }

    public static void Set(bool isEnabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (!isEnabled)
        {
            run.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        run.SetValue(ValueName, Command);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

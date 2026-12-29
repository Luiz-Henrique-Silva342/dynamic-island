using System.ComponentModel;
using System.Diagnostics;

namespace DynamicIsland.App;

internal static class AppLauncher
{
    /// <returns>Falso se o Windows não souber abrir o app por este identificador.</returns>
    public static bool TryOpen(string appId)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo($@"shell:AppsFolder\{appId}") { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception ex)
        {
            ErrorLog.WriteOnce(ex);
            return false;
        }
    }
}

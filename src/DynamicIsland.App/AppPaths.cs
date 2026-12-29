using System.IO;

namespace DynamicIsland.App;

internal static class AppPaths
{
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland");

    public static string ErrorLog { get; } = Path.Combine(Folder, "errors.log");
    public static string Settings { get; } = Path.Combine(Folder, "settings.json");
}

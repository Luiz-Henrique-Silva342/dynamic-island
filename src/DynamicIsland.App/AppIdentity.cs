using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;
using Windows.ApplicationModel;

namespace DynamicIsland.App;

/// <summary>Descobre o nome e o ícone de um app pelo identificador ou por uma janela dele.</summary>
internal static class AppIdentity
{
    // Moldura dos apps da loja: a janela não diz de qual app é.
    private const string StoreAppFrame = "ApplicationFrameHost";

    /// <returns>Nulo se a janela já fechou ou o Windows não disser de quem ela é.</returns>
    public static AttentionApp? OfWindow(nint window)
    {
        var processId = NativeMethods.ProcessIdOf(window);
        if (processId == 0
            || processId == Environment.ProcessId
            || NativeMethods.DescribeProcess(processId) is not { Path.Length: > 0 } process
            || Path.GetFileNameWithoutExtension(process.Path) == StoreAppFrame)
        {
            return null;
        }

        return process.AppId.Length > 0 && OfPackagedApp(process.AppId) is { } app
            ? app
            : new AttentionApp(process.Path, NameOfProgram(process.Path));
    }

    /// <returns>Nulo se o app não estiver instalado.</returns>
    public static AttentionApp? OfPackagedApp(string appId) =>
        Find(appId) is { } info ? new AttentionApp(appId, info.DisplayInfo.DisplayName) : null;

    public static async Task<ImageSource?> LoadIconAsync(string id, int pixels) => Path.IsPathFullyQualified(id)
        ? IconOfProgram(id)
        : await WinRtImage.LoadAsync(Find(id)?.DisplayInfo.GetLogo(new Windows.Foundation.Size(pixels, pixels)), pixels);

    private static AppInfo? Find(string appId)
    {
        try
        {
            return AppInfo.GetFromAppUserModelId(appId);
        }
        catch (Exception ex)
        {
            // Desinstalado, ou um componente do Windows que não é um app.
            ErrorLog.WriteOnce(ex);
            return null;
        }
    }

    private static string NameOfProgram(string path)
    {
        var description = File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() : null;
        return string.IsNullOrEmpty(description) ? Path.GetFileNameWithoutExtension(path) : description;
    }

    private static BitmapSource? IconOfProgram(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null)
            {
                return null;
            }

            var image = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            ErrorLog.WriteOnce(ex);
            return null;
        }
    }
}

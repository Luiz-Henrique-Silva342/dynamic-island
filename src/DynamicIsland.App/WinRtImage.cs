using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Storage.Streams;

namespace DynamicIsland.App;

internal static class WinRtImage
{
    /// <returns>A imagem, ou nulo se o app não fornecer uma que o Windows consiga ler.</returns>
    public static async Task<ImageSource?> LoadAsync(IRandomAccessStreamReference? reference, int pixelWidth)
    {
        if (reference is null)
        {
            return null;
        }

        try
        {
            using var source = await reference.OpenReadAsync();
            using var buffer = new MemoryStream();
            await source.AsStreamForRead().CopyToAsync(buffer);
            buffer.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = pixelWidth;
            image.StreamSource = buffer;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            // A imagem vem de outro app e pode falhar de muitas formas; sem ela, a ilha usa um símbolo.
            ErrorLog.WriteOnce(ex);
            return null;
        }
    }
}

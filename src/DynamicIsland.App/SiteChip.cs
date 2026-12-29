using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.App;

/// <summary>Um site como aparece na ilha aberta.</summary>
public sealed record SiteChip(string Id, string Name, string Count, bool HasUnread, string Description, Brush Color)
{
    public static SiteChip From(SiteStatus status)
    {
        var color = new SolidColorBrush((Color)ColorConverter.ConvertFromString(status.Site.Color));
        color.Freeze();
        var description = status.Unread > 0
            ? $"Abrir {status.Site.Name}, {status.Unread} não lidas"
            : $"Abrir {status.Site.Name}";
        return new SiteChip(
            status.Site.Id, status.Site.Name, Format(status.Unread), status.Unread > 0, description, color);
    }

    public static string Format(int count) => count > 99 ? "99+" : $"{count}";
}

namespace DynamicIsland.Core;

public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public bool Covers(ScreenRect other) =>
        Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
}

public static class FullscreenRule
{
    // Janelas do próprio Windows que cobrem a tela sem serem um app em tela cheia:
    // área de trabalho, Alt+Tab / Visão de Tarefas e menu Iniciar / busca.
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW",
        "XamlExplorerHostIslandWindow",
        "Windows.UI.Core.CoreWindow",
    };

    /// <param name="hasCaption">
    /// Janelas maximizadas também cobrem a tela quando a barra de tarefas se oculta
    /// sozinha, mas mantêm a barra de título; as de tela cheia não.
    /// </param>
    public static bool IsFullscreen(ScreenRect window, ScreenRect monitor, bool hasCaption, string className) =>
        !hasCaption && !ShellClasses.Contains(className) && window.Covers(monitor);
}

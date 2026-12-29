namespace DynamicIsland.App;

/// <summary>Diz se um app em tela cheia ocupa o monitor onde a ilha está.</summary>
internal sealed class ForegroundWatcher
{
    private nint _fullscreenWindow;

    public bool IsFullscreenOnMonitorOf(nint island)
    {
        var foreground = NativeMethods.GetForegroundWindow();

        // Com o foco em outro monitor, o vídeo ou jogo no da ilha continua na tela.
        if (foreground != 0 && !NativeMethods.AreOnSameMonitor(foreground, island))
        {
            return _fullscreenWindow != 0
                && NativeMethods.AreOnSameMonitor(_fullscreenWindow, island)
                && NativeMethods.IsFullscreen(_fullscreenWindow);
        }

        var isFullscreen = foreground != 0
            && (NativeMethods.IsFullscreen(foreground) || NativeMethods.IsExclusiveFullscreenRunning());
        _fullscreenWindow = isFullscreen ? foreground : 0;
        return isFullscreen;
    }
}

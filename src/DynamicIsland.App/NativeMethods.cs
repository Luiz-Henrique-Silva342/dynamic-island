using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DynamicIsland.Core;

[assembly: DisableRuntimeMarshalling]

namespace DynamicIsland.App;

internal static partial class NativeMethods
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const long WsCaption = 0x00C00000;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExNoActivate = 0x08000000;
    private const uint MonitorDefaultToNearest = 2;
    private const double DefaultDpi = 96;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint AsfwAny = uint.MaxValue;
    private const int QunsRunningD3dFullScreen = 3;

    /// <summary>Clicar na janela não tira o foco do app em uso, e ela não aparece no Alt+Tab.</summary>
    public static void MakeNonActivating(nint window) =>
        SetWindowLongPtr(window, GwlExStyle, GetWindowLongPtr(window, GwlExStyle) | (nint)(WsExNoActivate | WsExToolWindow));

    public static bool IsExclusiveFullscreenRunning() =>
        SHQueryUserNotificationState(out var state) == 0 && state == QunsRunningD3dFullScreen;

    public static bool AreOnSameMonitor(nint window, nint other) =>
        MonitorFromWindow(window, MonitorDefaultToNearest) == MonitorFromWindow(other, MonitorDefaultToNearest);

    /// <summary>A janela está visível e ocupa o monitor inteiro?</summary>
    public static bool IsFullscreen(nint window)
    {
        if (!IsWindowVisible(window)
            || IsIconic(window)
            || !GetWindowRect(window, out var rect)
            || !TryGetMonitorInfo(MonitorFromWindow(window, MonitorDefaultToNearest), out var info))
        {
            return false;
        }

        var hasCaption = (GetWindowLongPtr(window, GwlStyle) & WsCaption) == WsCaption;
        return FullscreenRule.IsFullscreen(rect, info.Monitor, hasCaption, ClassNameOf(window));
    }

    /// <summary>
    /// Posiciona em pixels físicos: as medidas do WPF usam a escala de quando o app
    /// abriu e erram o lugar se a escala do Windows mudar depois.
    /// </summary>
    public static void MoveTo(nint window, int left, int top) =>
        SetWindowPos(window, 0, left, top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

    /// <summary>Pixels por unidade no monitor que contém o ponto; 1,5 na escala de 150%.</summary>
    public static double ScaleAt(int x, int y)
    {
        var monitor = MonitorFromPoint(new ScreenPoint { X = x, Y = y }, MonitorDefaultToNearest);
        return GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / DefaultDpi : 1;
    }

    private static bool TryGetMonitorInfo(nint monitor, out MonitorInfo info)
    {
        info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info);
    }

    public static void AllowAnyProcessToTakeForeground() => AllowSetForegroundWindow(AsfwAny);

    private static unsafe string ClassNameOf(nint window)
    {
        const int Capacity = 256;
        var buffer = stackalloc char[Capacity];
        return new string(buffer, 0, GetClassName(window, buffer, Capacity));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public ScreenRect Monitor;
        public ScreenRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(ScreenPoint point, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out ScreenRect rect);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(nint window, char* buffer, int capacity);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(nint icon);
}

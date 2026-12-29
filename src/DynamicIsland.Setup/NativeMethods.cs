using System;
using System.Runtime.InteropServices;

namespace DynamicIsland.Setup
{
    internal static class NativeMethods
    {
        private const int HwndBroadcast = 0xFFFF;
        private const uint WmSettingChange = 0x001A;
        private const uint SmtoAbortIfHung = 0x0002;

        /// <summary>Avisa os programas abertos de que o PATH mudou; terminais novos já reconhecem "island".</summary>
        public static void AnnounceEnvironmentChange() => SendMessageTimeout(
            new IntPtr(HwndBroadcast), WmSettingChange, IntPtr.Zero, "Environment", SmtoAbortIfHung, 1000, out _);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
        private static extern IntPtr SendMessageTimeout(
            IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
    }
}

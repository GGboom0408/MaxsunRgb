using System;
using System.Runtime.InteropServices;

namespace MaxsunRgb
{
    /// <summary>Keeps the non-client title bar consistent with the dark WinForms surface.</summary>
    internal static class NativeWindowStyle
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void ApplyDarkTitleBar(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            int enabled = 1;
            try { DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)); } catch { }
            try { DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int)); } catch { }
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace XuanFengDesk
{
    /// <summary>
    /// Win32 互操作：DWM 亚克力/Mica 背景、标题栏深色化、无边框窗口阴影、拖拽移动。
    /// </summary>
    internal static class Native
    {
        const int WCA_ACCENT_POLICY = 19;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        const int DWMWA_BORDER_COLOR = 34;

        [StructLayout(LayoutKind.Sequential)]
        struct AccentPolicy { public int AccentState; public int AccentFlags; public int GradientColor; public int AnimationId; }

        [StructLayout(LayoutKind.Sequential)]
        struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();

        const int WM_NCLBUTTONDOWN = 0xA1;
        const int HTCAPTION = 0x2;

        /// <summary>ACCENT_ENABLE_ACRYLICBLURBEHIND=4，1803+ 支持；失败返回 false。</summary>
        public static bool EnableAcrylic(Window w, uint abgrTint, int opacityAlpha = 0xC0)
        {
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return false;
                // GradientColor 为 AABBGGRR
                int gradient = (opacityAlpha << 24) | ((int)(abgrTint & 0x00FFFFFF) & 0xFF) << 16
                               | (int)((abgrTint >> 8) & 0xFF) << 8 | (int)((abgrTint >> 16) & 0xFF);
                var policy = new AccentPolicy { AccentState = 4, AccentFlags = 2, GradientColor = gradient, AnimationId = 0 };
                int sz = Marshal.SizeOf(policy);
                var ptr = Marshal.AllocHGlobal(sz);
                Marshal.StructureToPtr(policy, ptr, false);
                var data = new WindowCompositionAttributeData { Attribute = WCA_ACCENT_POLICY, Data = ptr, SizeOfData = sz };
                int hr = SetWindowCompositionAttribute(hwnd, ref data);
                Marshal.FreeHGlobal(ptr);
                return hr != 0;
            }
            catch { return false; }
        }

        public static void UseDarkTitleBar(Window w, bool dark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd == IntPtr.Zero) return;
                int v = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref v, 4) != 0)
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref v, 4);
                int border = dark ? 0x3A3A3A : 0xE1E1E1;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, 4);
            }
            catch { }
        }

        /// <summary>自定义标题栏拖拽。</summary>
        public static void DragMove(Window w)
        {
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
            catch { }
        }
    }
}

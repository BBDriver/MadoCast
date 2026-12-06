using System;
using System.Runtime.InteropServices;

namespace MadoCast.Interop
{
    /// <summary>タイトルバーの見た目（ダーク対応と、隠し要素 F-18 の色替え）。</summary>
    internal static class Dwm
    {
        public const int UseImmersiveDarkMode = 20;  // DWMWA_USE_IMMERSIVE_DARK_MODE
        public const int CaptionColor = 35;          // DWMWA_CAPTION_COLOR
        public const int TextColor = 36;             // DWMWA_TEXT_COLOR
        public const int ColorDefault = unchecked((int)0xFFFFFFFF);  // DWMWA_COLOR_DEFAULT

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static int SetInt(IntPtr hwnd, int attribute, int value)
        {
            return DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }
    }
}

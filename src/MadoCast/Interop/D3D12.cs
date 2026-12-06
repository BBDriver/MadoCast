using System;
using System.Runtime.InteropServices;

namespace MadoCast.Interop
{
    /// <summary>d3d12 が使えるかの判定だけに使う（内部設計 5 章「自動」の切替え、7 章 D-08）。</summary>
    internal static class D3D12
    {
        public const int FeatureLevel11_0 = 0xB000;  // D3D_FEATURE_LEVEL_11_0

        public static readonly Guid DeviceIid = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");  // ID3D12Device

        /// <summary>ppDevice に null を渡すと、デバイスを作らずに「作れるか」だけを確かめる（作れるなら S_FALSE）。</summary>
        [DllImport("d3d12.dll")]
        public static extern int D3D12CreateDevice(IntPtr adapter, int minimumFeatureLevel, [In] ref Guid riid, IntPtr ppDevice);
    }
}

using System;
using MadoCast.Engine;
using MadoCast.Interop;

namespace MadoCast.Services
{
    /// <summary>既定のグラフィックスで d3d12（機能レベル 11_0）のデバイスを作れるか。</summary>
    public sealed class GraphicsSupport : IGraphicsSupport
    {
        public bool IsD3D12Available()
        {
            try
            {
                var iid = D3D12.DeviceIid;
                return D3D12.D3D12CreateDevice(IntPtr.Zero, D3D12.FeatureLevel11_0, ref iid, IntPtr.Zero) >= 0;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }
    }
}

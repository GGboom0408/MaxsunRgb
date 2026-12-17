using System;
using System.Collections.Generic;

namespace MaxsunRgb
{
    /// <summary>
    /// Device boundary used by the runtime. LedController owns the real WinUSB
    /// transport; tests supply an in-memory implementation to verify scheduling,
    /// retries and exact frames without touching a controller.
    /// </summary>
    public interface ILedDevice : IDisposable
    {
        bool Connected { get; }
        string DevicePath { get; }
        Action<string> Log { get; set; }
        bool Connect(out string error);
        bool WriteFrames(IList<LedFrame> frames);
        void Disconnect();
    }
}

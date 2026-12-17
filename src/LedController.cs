using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace MaxsunRgb
{
    /// <summary>
    /// Serialized, checked transport for the ENE controller. A batch stages every
    /// channel's LED RAM first and then commits each selected channel through its
    /// own register block. It never broadcasts a strobe to an unselected output.
    /// </summary>
    public sealed class LedController : ILedDevice
    {
        /// <summary>Transfer granularity used by the independently tested ENE driver.</summary>
        public const int TransferChunkBytes = 96;
        private static readonly ushort[] HandshakeRegisters =
        {
            0xB500, 0x4000, 0x4001, 0x0244, 0xE0A1, 0xE7A1,
            0xE0A2, 0xE0A4, 0xE0A6, 0xE0A8, 0xE0AA
        };

        private readonly object _gate = new object();
        private readonly Func<ILedTransport> _factory;
        // Reused under _gate. Transports consume the span synchronously; the
        // bundled WinUSB path and the verification fake both do.
        private readonly byte[] _chunk96 = new byte[TransferChunkBytes];
        private readonly byte[] _chunk3 = new byte[3];
        private readonly byte[] _one = new byte[] { 0x01 };
        private readonly byte[] _zero = new byte[] { 0x00 };
        private ILedTransport _device;
        private bool _disposed;

        public Action<string> Log { get; set; }
        /// <summary>Hardware settle delay after a commit. Tests may set this to zero.</summary>
        public int SettleMilliseconds = 12;

        public LedController() : this(delegate { return new WinUsbDevice(); }) { }

        public LedController(Func<ILedTransport> factory)
        {
            if (factory == null) throw new ArgumentNullException("factory");
            _factory = factory;
        }

        public bool Connected
        {
            get
            {
                lock (_gate) return _device != null && _device.IsOpen;
            }
        }

        public string DevicePath
        {
            get
            {
                lock (_gate) return _device == null ? null : _device.Path;
            }
        }

        public bool Connect(out string error)
        {
            lock (_gate)
            {
                error = null;
                if (_disposed) { error = "控制器对象已释放。"; return false; }
                if (_device != null && _device.IsOpen) return true;
                CloseDevice();
                ILedTransport candidate = null;
                try
                {
                    candidate = _factory();
                    string openError;
                    if (!candidate.Open(out openError))
                    {
                        error = openError ?? "无法打开控制器。";
                        candidate.Dispose();
                        return false;
                    }
                    _device = candidate;
                    return true;
                }
                catch (Exception ex)
                {
                    if (candidate != null) { try { candidate.Dispose(); } catch { } }
                    error = "连接控制器时发生异常: " + ex.Message;
                    return false;
                }
            }
        }

        public void Disconnect()
        {
            lock (_gate) CloseDevice();
        }

        private void CloseDevice()
        {
            if (_device != null)
            {
                try { _device.Dispose(); } catch { }
                _device = null;
            }
        }

        private bool RegisterWrite(ushort address, byte[] data, LedChannel channel, string operation)
        {
            if (_device.Write(address, data)) return true;
            string what = channel.Name + " " + operation;
            return ReportWriteFailure(address, what);
        }

        private bool WritePayload(LedChannel channel, int offset, int count, byte[] data)
        {
            ushort address = (ushort)(channel.LedAddress + offset);
            if (_device.Write(address, data)) return true;
            string what = channel.Name + " 像素 " + offset + ".." + (offset + count - 1);
            return ReportWriteFailure(address, what);
        }

        private bool ReportWriteFailure(ushort address, string what)
        {
            string detail = _device.LastError;
            RaiseLog("写入失败 [" + what + "] @0x" + address.ToString("X4") + "：" + (String.IsNullOrEmpty(detail) ? "设备未返回成功。" : detail));
            return false;
        }

        private byte[] RegisterRead(ushort address, int length, LedChannel channel, string operation)
        {
            IReadScratchTransport scratch = _device as IReadScratchTransport;
            byte[] result = scratch != null ? scratch.ReadReusable(address, length) : _device.Read(address, length);
            if (result != null && result.Length == length) return result;
            string detail = _device.LastError;
            string what = channel == null ? operation : channel.Name + " " + operation;
            RaiseLog("读取失败 [" + what + "] @0x" + address.ToString("X4") + "：" + (String.IsNullOrEmpty(detail) ? "设备返回空数据。" : detail));
            return null;
        }

        private void RaiseLog(string message)
        {
            Action<string> handler = Log;
            if (handler != null)
            {
                try { handler(message); } catch { }
            }
        }

        private void ValidateFrames(IList<LedFrame> frames)
        {
            if (frames == null) throw new ArgumentNullException("frames");
            int usedMask = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                LedFrame frame = frames[i];
                if (frame == null || frame.Channel == null) throw new ArgumentException("帧列表包含空项。");
                int index = frame.Channel.Index;
                if (index < 0 || index >= LedChannel.All.Length || !Object.ReferenceEquals(frame.Channel, LedChannel.All[index]))
                    throw new ArgumentException("未知的通道定义。");
                int bit = 1 << index;
                if ((usedMask & bit) != 0) throw new ArgumentException("同一批次不能重复提交通道: " + frame.Channel.Name);
                usedMask |= bit;
                if (frame.Data == null || frame.Data.Length != frame.Channel.PayloadLength)
                    throw new ArgumentException("帧长度与通道不匹配: " + frame.Channel.Name);
                LedColorOrder.Require(frame.Order);
            }
        }

        /// <summary>
        /// Writes an already encoded batch. Returns true only if every handshake,
        /// payload chunk, configuration register and commit was acknowledged.
        /// </summary>
        public bool WriteFrames(IList<LedFrame> frames)
        {
            if (frames == null) throw new ArgumentNullException("frames");
            ValidateFrames(frames);
            lock (_gate)
            {
                if (_disposed) { RaiseLog("控制器对象已释放。"); return false; }
                if (_device == null || !_device.IsOpen)
                {
                    RaiseLog("控制器尚未连接。");
                    return false;
                }
                if (frames.Count == 0) return true;

                // Handshake once per batch, as in the vendor plugin's render loop.
                foreach (ushort register in HandshakeRegisters)
                {
                    int length = register == 0xE0A2 || register == 0xE0A4 || register == 0xE0A6 ||
                                 register == 0xE0A8 || register == 0xE0AA ? 2 : (register == 0xB500 ? 5 : 1);
                    if (RegisterRead(register, length, null, "握手") == null) return false;
                }

                // Phase 1: stage all LED RAM. No output is latched during this phase.
                for (int i = 0; i < frames.Count; i++)
                {
                    LedFrame frame = frames[i];
                    if (RegisterRead(0xE0A2, 8, frame.Channel, "帧同步") == null) return false;
                    int offset = 0;
                    while (offset < frame.Data.Length)
                    {
                        int count = Math.Min(TransferChunkBytes, frame.Data.Length - offset);
                        byte[] chunk;
                        if (count == _chunk96.Length) chunk = _chunk96;
                        else if (count == _chunk3.Length) chunk = _chunk3;
                        else chunk = new byte[count];
                        Buffer.BlockCopy(frame.Data, offset, chunk, 0, count);
                        if (!WritePayload(frame.Channel, offset, count, chunk)) return false;
                        offset += count;
                    }
                }

                // Phase 2: program non-latching timing/mode registers on selected channels only.
                for (int i = 0; i < frames.Count; i++)
                {
                    LedChannel ch = frames[i].Channel;
                    if (!RegisterWrite(ch.ModeAddress, _one, ch, "模式")) return false;
                    if (!RegisterWrite(ch.SpeedAddress, _zero, ch, "速度")) return false;
                    if (!RegisterWrite(ch.DirectionAddress, _zero, ch, "方向")) return false;
                    if (!RegisterWrite(ch.BrightnessAddress, _zero, ch, "硬件亮度")) return false;
                }

                // Phase 3: per-channel commit. No legacy four-port broadcast is sent.
                for (int i = 0; i < frames.Count; i++)
                {
                    LedChannel ch = frames[i].Channel;
                    if (!RegisterWrite(ch.CommitAddress, _one, ch, "提交")) return false;
                }

                int settle = SettleMilliseconds;
                if (settle > 0) Thread.Sleep(settle);
                return true;
            }
        }

        /// <summary>Convenience for CLI/tests: encodes and applies one solid channel.</summary>
        public bool ApplySolid(int channelIndex, Color color, int percent, string order)
        {
            LedChannel channel = LedChannel.Get(channelIndex);
            LedFrame frame = new LedFrame(channel, order, FrameEncoder.EncodeSolid(channel, color, percent, order));
            return WriteFrames(new List<LedFrame> { frame });
        }

        public bool TurnOff(int channelIndex, string order)
        {
            return ApplySolid(channelIndex, Color.Black, 0, order);
        }

        /// <summary>Diagnostic register read, serialized with frame writes.</summary>
        public byte[] ReadRegister(ushort register, int length)
        {
            lock (_gate)
            {
                if (_device == null || !_device.IsOpen) return null;
                return _device.Read(register, length);
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                CloseDevice();
            }
        }
    }
}

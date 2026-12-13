using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MaxsunRgb
{
    // ---------------------------------------------------------------------
    // 协议执行器
    // ---------------------------------------------------------------------
    public sealed class LedController : IDisposable
    {
        WinUsbDevice _dev;
        public Action<string> Log = delegate { };

        // 硬件色序：物理灯珠的通道排列。硬件按此顺序解释我们写入的三个字节。
        // 实测本机（MS-B760M GAMING WIFI ACE D4）为 RBG（绿、蓝互换），
        // 其它主板可改为 RGB / GRB / RBG / BGR / GBR / BRG。
        public static string ColorOrder = "RBG";

        /// <summary>按当前色序把 (r,g,b) 写入 dst[offset..offset+2]。</summary>
        public static void WriteColor(byte[] dst, int offset, byte r, byte g, byte b)
        {
            string o = (ColorOrder ?? "RGB").ToUpperInvariant();
            for (int i = 0; i < 3; i++)
            {
                char c = i < o.Length ? o[i] : "RGB"[i];
                dst[offset + i] = c == 'R' ? r : (c == 'G' ? g : b);
            }
        }

        public bool Connected { get { return _dev != null && _dev.IsOpen; } }
        public string DevicePath { get { return _dev == null ? null : _dev.Path; } }

        public bool Connect()
        {
            Disconnect();
            WinUsbDevice.Trace = Log;
            var d = new WinUsbDevice();
            string err;
            if (!d.Open(out err))
            {
                Log("打开设备失败: " + err);
                return false;
            }
            _dev = d;
            Log("已连接: " + d.Path);
            return true;
        }

        public void Disconnect()
        {
            if (_dev != null) { _dev.Dispose(); _dev = null; }
        }

        public void Dispose() { Disconnect(); }

        public void DumpRegisters()
        {
            if (!Connected) return;
            Log("--- 寄存器快照 ---");
            foreach (var r in new ushort[] { 0x4000, 0x4001, 0x0244, 0xE7A1 })
            {
                var v = _dev.Read(r, 1);
                Log(string.Format("  0x{0:X4} = {1}", r, v == null ? "<读失败>" : BitConverter.ToString(v)));
            }
            foreach (var r in new ushort[] { 0xE0A2, 0xE0A4, 0xE0A6, 0xE0A8, 0xE0AA })
            {
                var v = _dev.Read(r, 2);
                Log(string.Format("  0x{0:X4} = {1}", r, v == null ? "<读失败>" : BitConverter.ToString(v)));
            }
        }

        /// <summary>把纯色写入某通道（brightness 为 0-100 百分比，按比例缩放 RGB；亮度寄存器固定写 0，与原厂插件一致）</summary>
        public bool ApplySolid(LedChannel ch, Color color, int percent)
        {
            if (!Connected) return false;
            percent = Math.Max(0, Math.Min(100, percent));
            double k = percent / 100.0;
            byte r = (byte)(color.R * k), g = (byte)(color.G * k), b = (byte)(color.B * k);

            var data = new byte[ch.LedCount * 3];
            for (int i = 0; i < ch.LedCount; i++) WriteColor(data, i * 3, r, g, b);
            return ApplyFrame(ch, data, 0);
        }

        // 原厂插件的 readCommitLongPacket
        void ReadCommitLong()
        {
            var v = _dev.Read(0xB500, 5);
            foreach (var r in new ushort[] { 0x4000, 0x4001, 0x0244, 0xE0A1, 0xE7A1 }) _dev.Read(r, 1);
            foreach (var r in new ushort[] { 0xE0A2, 0xE0A4, 0xE0A6, 0xE0A8, 0xE0AA }) _dev.Read(r, 2);
        }

        bool WriteChecked(ushort reg, byte[] data)
        {
            uint t;
            bool ok = _dev.Control(0x40, 0x80, 0, reg, data, out t);
            if (!ok || t != data.Length)
            {
                Log(string.Format("写 0x{0:X4} 失败: ok={1} transferred={2}/{3}", reg, ok, t, data.Length));
                return false;
            }
            return true;
        }

        /// <summary>写入一帧 LED 数据并提交（严格照 Maxsun_ENE_Chip_6k7750.js 的顺序）</summary>
        public bool ApplyFrame(LedChannel ch, byte[] rgbData, int brightnessReg)
        {
            if (!Connected) return false;
            ReadCommitLong();                       // 每帧前读一次
            _dev.Read(0xE0A2, 8);                   // readCommitPacket
            if (!WriteChecked(ch.Addr, rgbData)) return false;
            WriteChecked(ch.Mode, new byte[] { 0x01 });
            WriteChecked(ch.Speed, new byte[] { 0x00 });
            WriteChecked(ch.Direction, new byte[] { 0x00 });
            WriteChecked(ch.Brightness, new byte[] { (byte)brightnessReg }); // 原厂固定 0x00
            WriteChecked(ch.Commit, new byte[] { 0x01 });
            foreach (var r in LedChannel.CommitPackets) WriteChecked(r, new byte[] { 0x01 });
            Thread.Sleep(12);
            return true;
        }

        public bool TurnOff(LedChannel ch)
        {
            return ApplySolid(ch, Color.Black, 0);
        }
    }
}

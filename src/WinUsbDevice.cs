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
    // WinUSB 封装
    // ---------------------------------------------------------------------
    public sealed class WinUsbDevice : IDisposable
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x80;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct WINUSB_SETUP_PACKET
        {
            public byte RequestType;
            public byte Request;
            public ushort Value;
            public ushort Index;
            public ushort Length;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Initialize(IntPtr dev, out IntPtr iface);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_Free(IntPtr iface);
        [DllImport("winusb.dll", SetLastError = true)]
        static extern bool WinUsb_ControlTransfer(IntPtr iface, WINUSB_SETUP_PACKET setup, byte[] buffer, uint length, out uint transferred, IntPtr overlapped);

        IntPtr _file = new IntPtr(-1);
        IntPtr _winusb;

        public string Path { get; private set; }
        public bool IsOpen { get { return _winusb != IntPtr.Zero; } }

        public static Action<string> Trace = delegate { };

        public static string[] FindCandidatePaths()
        {
            var list = new List<string>();
            // 优先使用注册表里确认过的设备路径（大小写与系统一致）
            list.Add(@"\\?\USB#VID_0CF2&PID_7750&MI_00#6&3153e1a2&0&0000#{6987b675-8cbc-4bd3-a557-c627cea223dc}");
            // 已知的 ENE WinUSB 接口 GUID
            foreach (string g in new[] {
                "6987b675-8cbc-4bd3-a557-c627cea223dc",
                "dee824ef-729b-4a0e-9c14-b7117d33a817" })
            {
                try
                {
                    Guid guid = new Guid(g);
                    IntPtr set = SetupDiGetClassDevsW(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                    if (set == new IntPtr(-1)) continue;
                    var did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
                    {
                        string p = GetDetail(set, ref did);
                        if (!string.IsNullOrEmpty(p) && p.IndexOf("vid_0cf2", StringComparison.OrdinalIgnoreCase) >= 0)
                            list.Add(p);
                    }
                    SetupDiDestroyDeviceInfoList(set);
                }
                catch { }
            }
            // 兜底：手工拼常见路径
            return list.ToArray();
        }

        const int DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SP_DEVICE_INTERFACE_DETAIL_DATA_W { public uint cbSize; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)] public string DevicePath; }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevsW(ref Guid guid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA did, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        static string GetDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA did)
        {
            uint req;
            SetupDiGetDeviceInterfaceDetailW(set, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
            if (req == 0) return null;
            IntPtr buf = Marshal.AllocHGlobal((int)req);
            try
            {
                // cbSize 在 64 位下为 8，32 位下为 6
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetailW(set, ref did, buf, req, out req, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        public bool Open(out string error)
        {
            error = null;
            var tried = new List<string>();
            foreach (string p in FindCandidatePaths())
            {
                if (tried.Contains(p)) continue;
                tried.Add(p);
                // 同一路径先同步打开，失败再用 FILE_FLAG_OVERLAPPED 重试
                foreach (uint flags in new uint[] { FILE_ATTRIBUTE_NORMAL, 0x40000000u })
                {
                    IntPtr h = CreateFileW(p, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                           IntPtr.Zero, OPEN_EXISTING, flags, IntPtr.Zero);
                    if (h == new IntPtr(-1))
                    {
                        int e = Marshal.GetLastWin32Error();
                        error = string.Format("CreateFile 失败 (Win32 {0}) : {1}", e, p);
                        Trace("  [x] CreateFile Win32=" + e + " flags=0x" + flags.ToString("X"));
                        break; // 打不开就没必要换 flags 了
                    }
                    IntPtr iface;
                    if (WinUsb_Initialize(h, out iface))
                    {
                        _file = h; _winusb = iface; Path = p;
                        Trace("  [√] 已打开: " + p + " (flags=0x" + flags.ToString("X") + ")");
                        error = null;
                        return true;
                    }
                    int ie = Marshal.GetLastWin32Error();
                    Trace("  [x] WinUsb_Initialize Win32=" + ie + " flags=0x" + flags.ToString("X"));
                    CloseHandle(h);
                    error = "WinUsb_Initialize 失败 (Win32 " + ie + ")";
                    if (ie != 6) break; // 只有 ERROR_INVALID_HANDLE 才值得换 flags 重试
                }
            }
            return false;
        }

        public bool Control(byte requestType, byte request, ushort value, ushort index, byte[] data, out uint transferred)
        {
            transferred = 0;
            if (!IsOpen) return false;
            var setup = new WINUSB_SETUP_PACKET
            {
                RequestType = requestType,
                Request = request,
                Value = value,
                Index = index,
                Length = (ushort)(data == null ? 0 : data.Length)
            };
            return WinUsb_ControlTransfer(_winusb, setup, data ?? new byte[0], (uint)(data == null ? 0 : data.Length), out transferred, IntPtr.Zero);
        }

        public byte[] Read(ushort reg, int len)
        {
            byte[] buf = new byte[len];
            uint t;
            if (!Control(0xC0, 0x81, 0, reg, buf, out t)) return null;
            if (t != len) { byte[] r = new byte[t]; Array.Copy(buf, r, t); return r; }
            return buf;
        }

        public bool Write(ushort reg, params byte[] data)
        {
            uint t;
            return Control(0x40, 0x80, 0, reg, data, out t);
        }

        public bool WriteByte(ushort reg, byte v) { return Write(reg, v); }

        public void Dispose()
        {
            if (_winusb != IntPtr.Zero) { WinUsb_Free(_winusb); _winusb = IntPtr.Zero; }
            if (_file != new IntPtr(-1)) { CloseHandle(_file); _file = new IntPtr(-1); }
        }
    }
}

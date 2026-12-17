using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MaxsunRgb
{
    /// <summary>Minimal transport contract; also lets protocol tests run without a controller.</summary>
    public interface ILedTransport : IDisposable
    {
        string Path { get; }
        bool IsOpen { get; }
        string LastError { get; }
        bool Open(out string error);
        byte[] Read(ushort register, int length);
        bool Write(ushort register, byte[] data);
    }

    /// <summary>Internal scratch-read path used only when the returned bytes are consumed synchronously.</summary>
    public interface IReadScratchTransport
    {
        byte[] ReadReusable(ushort register, int length);
    }

    /// <summary>Synchronous WinUSB wrapper for VID_0CF2 / PID_7750, interface MI_00.</summary>
    public sealed class WinUsbDevice : ILedTransport, IReadScratchTransport
    {
        private static readonly byte[] EmptyTransfer = new byte[0];
        private readonly Dictionary<int, byte[]> _readScratch = new Dictionary<int, byte[]>();
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WINUSB_SETUP_PACKET
        {
            public byte RequestType;
            public byte Request;
            public ushort Value;
            public ushort Index;
            public ushort Length;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_Initialize(IntPtr device, out IntPtr interfaceHandle);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_Free(IntPtr interfaceHandle);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_ControlTransfer(IntPtr interfaceHandle, WINUSB_SETUP_PACKET setup,
            byte[] buffer, uint length, out uint transferred, IntPtr overlapped);

        private IntPtr _file = InvalidHandle;
        private IntPtr _winusb = IntPtr.Zero;

        public string Path { get; private set; }
        public string LastError { get; private set; }
        public bool IsOpen { get { return _winusb != IntPtr.Zero; } }

        public static string[] FindCandidatePaths()
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Registry-confirmed path on the machine this project was built for.
            string known = @"\\?\USB#VID_0CF2&PID_7750&MI_00#6&3153e1a2&0&0000#{6987b675-8cbc-4bd3-a557-c627cea223dc}";
            list.Add(known);
            seen.Add(known);
            foreach (string text in new[] {
                "6987b675-8cbc-4bd3-a557-c627cea223dc",
                "dee824ef-729b-4a0e-9c14-b7117d33a817" })
            {
                try
                {
                    Guid guid = new Guid(text);
                    IntPtr set = SetupDiGetClassDevsW(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                    if (set == InvalidHandle) continue;
                    try
                    {
                        SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                        did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                        for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
                        {
                            string path = GetDetail(set, ref did);
                            if (!String.IsNullOrEmpty(path) &&
                                path.IndexOf("vid_0cf2", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                path.IndexOf("pid_7750", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                seen.Add(path))
                                list.Add(path);
                        }
                    }
                    finally { SetupDiDestroyDeviceInfoList(set); }
                }
                catch { }
            }
            return list.ToArray();
        }

        private const int DIGCF_PRESENT = 0x2;
        private const int DIGCF_DEVICEINTERFACE = 0x10;
        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid guid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid,
            uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA did,
            IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        private static string GetDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA did)
        {
            uint required;
            SetupDiGetDeviceInterfaceDetailW(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
            if (required == 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)required);
            try
            {
                Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetailW(set, ref did, buffer, required, out required, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(new IntPtr(buffer.ToInt64() + 4));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public bool Open(out string error)
        {
            CloseHandles();
            LastError = null;
            string last = "未找到 ENE 0CF2:7750 WinUSB 接口。";
            foreach (string path in FindCandidatePaths())
            {
                foreach (uint flags in new[] { FILE_ATTRIBUTE_NORMAL, FILE_FLAG_OVERLAPPED })
                {
                    IntPtr handle = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero, OPEN_EXISTING, flags, IntPtr.Zero);
                    if (handle == InvalidHandle)
                    {
                        int code = Marshal.GetLastWin32Error();
                        last = code == 5
                            ? "访问被拒绝 (Win32 5)：请以管理员身份运行，并确认设备已连接。"
                            : "无法打开控制器 (Win32 " + code + ")：" + path;
                        break;
                    }
                    IntPtr iface;
                    if (WinUsb_Initialize(handle, out iface))
                    {
                        _file = handle;
                        _winusb = iface;
                        Path = path;
                        LastError = null;
                        error = null;
                        return true;
                    }
                    int initError = Marshal.GetLastWin32Error();
                    CloseHandle(handle);
                    last = "WinUsb_Initialize 失败 (Win32 " + initError + ")：" + path;
                    if (initError != 6) break;
                }
            }
            error = last;
            LastError = last;
            return false;
        }

        private bool Control(byte requestType, byte request, ushort index, byte[] data, out uint transferred)
        {
            transferred = 0;
            if (!IsOpen)
            {
                LastError = "设备尚未连接。";
                return false;
            }
            int length = data == null ? 0 : data.Length;
            WINUSB_SETUP_PACKET setup = new WINUSB_SETUP_PACKET();
            setup.RequestType = requestType;
            setup.Request = request;
            setup.Value = 0;
            setup.Index = index;
            setup.Length = (ushort)length;
            bool ok = WinUsb_ControlTransfer(_winusb, setup, data ?? EmptyTransfer, (uint)length, out transferred, IntPtr.Zero);
            if (!ok)
            {
                int code = Marshal.GetLastWin32Error();
                LastError = "控制传输失败 (Win32 " + code + ")，寄存器 0x" + index.ToString("X4") + "。";
            }
            return ok;
        }

        public byte[] Read(ushort register, int length)
        {
            return ReadCore(register, length, false);
        }

        byte[] IReadScratchTransport.ReadReusable(ushort register, int length)
        {
            return ReadCore(register, length, true);
        }

        private byte[] ReadCore(ushort register, int length, bool reuse)
        {
            LastError = null;
            if (length <= 0 || length > 4096)
            {
                LastError = "无效的读取长度。";
                return null;
            }
            byte[] buffer;
            if (reuse)
            {
                if (!_readScratch.TryGetValue(length, out buffer))
                {
                    buffer = new byte[length];
                    _readScratch[length] = buffer;
                }
                else
                {
                    Array.Clear(buffer, 0, length);
                }
            }
            else
            {
                buffer = new byte[length];
            }
            uint transferred;
            if (!Control(0xC0, 0x81, register, buffer, out transferred)) return null;
            if (transferred != (uint)length)
            {
                LastError = "短读：寄存器 0x" + register.ToString("X4") + "，期望 " + length + "，实际 " + transferred + "。";
                return null;
            }
            return buffer;
        }

        public bool Write(ushort register, byte[] data)
        {
            LastError = null;
            if (data == null || data.Length == 0 || data.Length > 4096)
            {
                LastError = "无效的写入长度。";
                return false;
            }
            uint transferred;
            if (!Control(0x40, 0x80, register, data, out transferred)) return false;
            if (transferred != (uint)data.Length)
            {
                LastError = "短写：寄存器 0x" + register.ToString("X4") + "，期望 " + data.Length + "，实际 " + transferred + "。";
                return false;
            }
            return true;
        }

        private void CloseHandles()
        {
            if (_winusb != IntPtr.Zero) { WinUsb_Free(_winusb); _winusb = IntPtr.Zero; }
            if (_file != InvalidHandle) { CloseHandle(_file); _file = InvalidHandle; }
        }

        public void Dispose()
        {
            CloseHandles();
        }
    }
}

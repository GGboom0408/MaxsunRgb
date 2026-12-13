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
    // 通道定义（来源: Maxsun_ENE_Chip_6k7750.js）
    // ---------------------------------------------------------------------
    public sealed class LedChannel
    {
        public string Name;
        public ushort Addr;
        public ushort Commit;
        public ushort Mode;
        public ushort Speed;
        public ushort Direction;
        public ushort Brightness;
        public int LedCount;

        public static readonly LedChannel[] All = new[]
        {
            new LedChannel { Name = "ARGB 通道 1 (主板)", Addr = 0xE300, Commit = 0xE02F, Mode = 0xE021, Speed = 0xE022, Direction = 0xE023, Brightness = 0xE029, LedCount = 128 },
            new LedChannel { Name = "ARGB 通道 2",        Addr = 0xE480, Commit = 0xE03F, Mode = 0xE031, Speed = 0xE032, Direction = 0xE033, Brightness = 0xE039, LedCount = 128 },
            new LedChannel { Name = "12V RGB 1",          Addr = 0xE600, Commit = 0xE04F, Mode = 0xE041, Speed = 0xE042, Direction = 0xE043, Brightness = 0xE049, LedCount = 1 },
            new LedChannel { Name = "12V RGB 2",          Addr = 0xE603, Commit = 0xE05F, Mode = 0xE051, Speed = 0xE052, Direction = 0xE053, Brightness = 0xE059, LedCount = 1 },
        };

        // 全局“提交”寄存器（每次应用灯效后写 1）
        public static readonly ushort[] CommitPackets = { 0xE021, 0xE02F, 0xE031, 0xE03F };
    }
}

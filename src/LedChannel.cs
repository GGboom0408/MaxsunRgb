using System;

namespace MaxsunRgb
{
    /// <summary>Fixed controller layout for the ENE 0CF2:7750 implementation.</summary>
    public sealed class LedChannel
    {
        public readonly int Index;
        public readonly string Code;
        public readonly string Name;
        public readonly string Subtitle;
        public readonly bool Addressable;
        public readonly ushort LedAddress;
        public readonly ushort CommitAddress;
        public readonly ushort ModeAddress;
        public readonly ushort SpeedAddress;
        public readonly ushort DirectionAddress;
        public readonly ushort BrightnessAddress;
        public readonly int LedCount;

        private LedChannel(int index, string code, string name, string subtitle, bool addressable,
            ushort ledAddress, ushort commitAddress, ushort modeAddress, ushort speedAddress,
            ushort directionAddress, ushort brightnessAddress, int ledCount)
        {
            Index = index;
            Code = code;
            Name = name;
            Subtitle = subtitle;
            Addressable = addressable;
            LedAddress = ledAddress;
            CommitAddress = commitAddress;
            ModeAddress = modeAddress;
            SpeedAddress = speedAddress;
            DirectionAddress = directionAddress;
            BrightnessAddress = brightnessAddress;
            LedCount = ledCount;
        }

        public int PayloadLength { get { return LedCount * 3; } }

        public static readonly LedChannel[] All =
        {
            new LedChannel(0, "argb1", "ARGB 1", "5V 可寻址 · 128 颗灯珠", true,
                0xE300, 0xE02F, 0xE021, 0xE022, 0xE023, 0xE029, 128),
            new LedChannel(1, "argb2", "ARGB 2", "5V 可寻址 · 128 颗灯珠", true,
                0xE480, 0xE03F, 0xE031, 0xE032, 0xE033, 0xE039, 128),
            new LedChannel(2, "rgb12v1", "12V RGB 1", "12V 模拟灯带 · 单区", false,
                0xE600, 0xE04F, 0xE041, 0xE042, 0xE043, 0xE049, 1),
            new LedChannel(3, "rgb12v2", "12V RGB 2", "12V 模拟灯带 · 单区", false,
                0xE603, 0xE05F, 0xE051, 0xE052, 0xE053, 0xE059, 1)
        };

        public static LedChannel Get(int index)
        {
            if (index < 0 || index >= All.Length) throw new ArgumentOutOfRangeException("index");
            return All[index];
        }
    }
}

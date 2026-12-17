using System;
using System.Collections.Generic;
using System.Drawing;

namespace MaxsunRgb
{
    /// <summary>Pure rendering code. Nothing here touches USB or global colour state.</summary>
    public static class FrameEncoder
    {
        public static int ClampPercent(int value)
        {
            return value < 0 ? 0 : (value > 100 ? 100 : value);
        }

        private static byte ScaleByte(byte value, int percent)
        {
            int scaled = (value * ClampPercent(percent) + 50) / 100;
            return (byte)(scaled < 0 ? 0 : (scaled > 255 ? 255 : scaled));
        }

        public static byte[] EncodeSolid(LedChannel channel, Color color, int percent, string order)
        {
            if (channel == null) throw new ArgumentNullException("channel");
            order = LedColorOrder.Require(order);
            byte[] data = new byte[channel.PayloadLength];
            FillSolid(data, channel.LedCount, color, percent, order);
            return data;
        }

        /// <summary>Fills a reusable buffer; each LED slot receives the same mapped colour.</summary>
        public static void FillSolid(byte[] destination, int ledCount, Color color, int percent, string order)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (ledCount < 0 || destination.Length < ledCount * 3) throw new ArgumentException("缓冲区过短。");
            order = LedColorOrder.Require(order);
            int p = ClampPercent(percent);
            byte r = ScaleByte(color.R, p);
            byte g = ScaleByte(color.G, p);
            byte b = ScaleByte(color.B, p);
            for (int i = 0; i < ledCount; i++)
                LedColorOrder.WritePixel(destination, i * 3, r, g, b, order);
        }

        public static byte[] EncodeRainbow(LedChannel channel, double baseHue, int percent, string order)
        {
            if (channel == null) throw new ArgumentNullException("channel");
            order = LedColorOrder.Require(order);
            byte[] data = new byte[channel.PayloadLength];
            int p = ClampPercent(percent);
            if (p == 0) return data;
            for (int i = 0; i < channel.LedCount; i++)
            {
                double hue = baseHue + (360.0 * i / channel.LedCount);
                Color c = HsvToRgb(hue, 1.0, p / 100.0);
                LedColorOrder.WritePixel(data, i * 3, c.R, c.G, c.B, order);
            }
            return data;
        }

        /// <summary>
        /// Engineering probe: drives one physical byte lane of one channel.
        /// This deliberately does not apply a colour order; the user's observed
        /// colour identifies what that lane actually drives.
        /// </summary>
        public static byte[] EncodeLaneProbe(LedChannel channel, int lane, byte level)
        {
            if (channel == null) throw new ArgumentNullException("channel");
            if (lane < 0 || lane > 2) throw new ArgumentOutOfRangeException("lane");
            byte[] data = new byte[channel.PayloadLength];
            for (int i = 0; i < channel.LedCount; i++) data[i * 3 + lane] = level;
            return data;
        }

        public static Color HsvToRgb(double hue, double saturation, double value)
        {
            hue = hue % 360.0;
            if (hue < 0) hue += 360.0;
            saturation = saturation < 0 ? 0 : (saturation > 1 ? 1 : saturation);
            value = value < 0 ? 0 : (value > 1 ? 1 : value);
            double c = value * saturation;
            double h = hue / 60.0;
            double x = c * (1.0 - Math.Abs((h % 2.0) - 1.0));
            double r = 0, g = 0, b = 0;
            if (h < 1) { r = c; g = x; }
            else if (h < 2) { r = x; g = c; }
            else if (h < 3) { g = c; b = x; }
            else if (h < 4) { g = x; b = c; }
            else if (h < 5) { r = x; b = c; }
            else { r = c; b = x; }
            double m = value - c;
            return Color.FromArgb(
                ToByte((r + m) * 255.0),
                ToByte((g + m) * 255.0),
                ToByte((b + m) * 255.0));
        }

        private static byte ToByte(double value)
        {
            int rounded = (int)Math.Round(value, MidpointRounding.AwayFromZero);
            return (byte)(rounded < 0 ? 0 : (rounded > 255 ? 255 : rounded));
        }
    }

    public sealed class LedFrame
    {
        public readonly LedChannel Channel;
        public readonly string Order;
        public readonly byte[] Data;

        public LedFrame(LedChannel channel, string order, byte[] data)
        {
            if (channel == null) throw new ArgumentNullException("channel");
            Order = LedColorOrder.Require(order);
            if (data == null) throw new ArgumentNullException("data");
            if (data.Length != channel.PayloadLength)
                throw new ArgumentException("帧长度与通道不匹配: " + channel.Name);
            Channel = channel;
            Data = data;
        }
    }

    public enum LightingEffect
    {
        Static,
        Breathing,
        Rainbow,
        Off,
        LaneProbe
    }

    public sealed class LightingPlan
    {
        public LightingEffect Effect = LightingEffect.Static;
        public Color Color = Color.FromArgb(0x58, 0xD7, 0xFF);
        public int Brightness = 100;
        public bool[] Selected = { true, true, false, false };
        public string[] Orders = { "RBG", "RBG", "RGB", "RGB" };
        public int ProbeChannel = -1;
        public int ProbeLane = 0;
        public long Revision;

        public LightingPlan Clone()
        {
            LightingPlan copy = (LightingPlan)MemberwiseClone();
            copy.Selected = (bool[])Selected.Clone();
            copy.Orders = (string[])Orders.Clone();
            return copy;
        }

        public void Normalize()
        {
            if (Selected == null || Selected.Length != LedChannel.All.Length)
            {
                bool[] fixedSelected = { true, true, false, false };
                if (Selected != null)
                    for (int i = 0; i < Math.Min(Selected.Length, fixedSelected.Length); i++) fixedSelected[i] = Selected[i];
                Selected = fixedSelected;
            }
            if (Orders == null) Orders = new string[LedChannel.All.Length];
            string[] normalized = new string[LedChannel.All.Length];
            for (int i = 0; i < normalized.Length; i++)
                normalized[i] = LedColorOrder.Normalize(Orders[i], LightingSettings.DefaultOrderFor(i));
            Orders = normalized;
            Brightness = FrameEncoder.ClampPercent(Brightness);
            if (Effect == LightingEffect.LaneProbe && (ProbeChannel < 0 || ProbeChannel >= LedChannel.All.Length))
                Effect = LightingEffect.Static;
        }
    }

    /// <summary>Turns a UI snapshot into bytes. All effects go through the same per-channel mapper.</summary>
    public static class LightingRenderer
    {
        public const double RainbowDegreesPerSecond = 120.0;
        public const double BreathPeriodSeconds = 2.8;

        public static List<LedFrame> Build(LightingPlan plan, double elapsedMilliseconds)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            plan.Normalize();
            // Always return one frame for every output. An unselected output is
            // explicitly black instead of being omitted: the controller latches
            // its last output, so omitting a channel would leave it stuck on.
            List<LedFrame> frames = new List<LedFrame>(LedChannel.All.Length);
            if (plan.Effect == LightingEffect.LaneProbe)
            {
                LedChannel probeChannel = LedChannel.Get(plan.ProbeChannel);
                for (int i = 0; i < LedChannel.All.Length; i++)
                {
                    LedChannel channel = LedChannel.Get(i);
                    if (i == plan.ProbeChannel)
                        frames.Add(new LedFrame(channel, "RGB", FrameEncoder.EncodeLaneProbe(channel, plan.ProbeLane, 0xFF)));
                    else
                        frames.Add(new LedFrame(channel, "RGB", FrameEncoder.EncodeSolid(channel, Color.Black, 0, "RGB")));
                }
                return frames;
            }
            for (int i = 0; i < LedChannel.All.Length; i++)
            {
                LedChannel channel = LedChannel.Get(i);
                string order = plan.Orders[i];
                if (!plan.Selected[i])
                {
                    frames.Add(new LedFrame(channel, order, FrameEncoder.EncodeSolid(channel, Color.Black, 0, order)));
                    continue;
                }
                byte[] data;
                switch (plan.Effect)
                {
                    case LightingEffect.Off:
                        data = FrameEncoder.EncodeSolid(channel, Color.Black, 0, order);
                        break;
                    case LightingEffect.Breathing:
                    {
                        double seconds = elapsedMilliseconds / 1000.0;
                        double wave = 0.10 + 0.90 * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * seconds / BreathPeriodSeconds));
                        int level = (int)Math.Round(plan.Brightness * wave, MidpointRounding.AwayFromZero);
                        data = FrameEncoder.EncodeSolid(channel, plan.Color, level, order);
                        break;
                    }
                    case LightingEffect.Rainbow:
                    {
                        double hue = (elapsedMilliseconds / 1000.0 * RainbowDegreesPerSecond) % 360.0;
                        data = FrameEncoder.EncodeRainbow(channel, hue, plan.Brightness, order);
                        break;
                    }
                    default:
                        data = FrameEncoder.EncodeSolid(channel, plan.Color, plan.Brightness, order);
                        break;
                }
                frames.Add(new LedFrame(channel, order, data));
            }
            return frames;
        }
    }
}

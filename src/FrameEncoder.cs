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
            byte[] data = new byte[channel.PayloadLength];
            FillRainbow(data, channel.LedCount, baseHue, percent, order);
            return data;
        }

        /// <summary>Allocation-free rainbow encoder for a reusable channel buffer.</summary>
        public static void FillRainbow(byte[] destination, int ledCount, double baseHue, int percent, string order)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (ledCount < 0 || destination.Length < ledCount * 3) throw new ArgumentException("缓冲区过短。");
            order = LedColorOrder.Require(order);
            int p = ClampPercent(percent);
            if (p == 0)
            {
                Array.Clear(destination, 0, ledCount * 3);
                return;
            }
            for (int i = 0; i < ledCount; i++)
            {
                double hue = baseHue + (360.0 * i / ledCount);
                Color c = HsvToRgb(hue, 1.0, p / 100.0);
                LedColorOrder.WritePixel(destination, i * 3, c.R, c.G, c.B, order);
            }
        }

        /// <summary>
        /// Engineering probe: drives one physical byte lane of one channel.
        /// This deliberately does not apply a colour order; the user's observed
        /// colour identifies what that lane actually drives.
        /// </summary>
        public static byte[] EncodeLaneProbe(LedChannel channel, int lane, byte level)
        {
            if (channel == null) throw new ArgumentNullException("channel");
            byte[] data = new byte[channel.PayloadLength];
            FillLaneProbe(data, channel.LedCount, lane, level);
            return data;
        }

        /// <summary>Overwrites a reusable buffer with one raw physical byte lane.</summary>
        public static void FillLaneProbe(byte[] destination, int ledCount, int lane, byte level)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (ledCount < 0 || destination.Length < ledCount * 3) throw new ArgumentException("缓冲区过短。");
            if (lane < 0 || lane > 2) throw new ArgumentOutOfRangeException("lane");
            Array.Clear(destination, 0, ledCount * 3);
            for (int i = 0; i < ledCount; i++) destination[i * 3 + lane] = level;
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
        public string Order { get; private set; }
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

        internal void SetOrder(string order)
        {
            Order = LedColorOrder.Require(order);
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
            if (Orders == null || Orders.Length != LedChannel.All.Length)
            {
                string[] fixedOrders = new string[LedChannel.All.Length];
                if (Orders != null)
                    for (int i = 0; i < Math.Min(Orders.Length, fixedOrders.Length); i++) fixedOrders[i] = Orders[i];
                Orders = fixedOrders;
            }
            // Normalize in place: the worker calls this before every frame.
            for (int i = 0; i < Orders.Length; i++)
                Orders[i] = LedColorOrder.Normalize(Orders[i], LightingSettings.DefaultOrderFor(i));
            Brightness = FrameEncoder.ClampPercent(Brightness);
            if (Effect == LightingEffect.LaneProbe && (ProbeChannel < 0 || ProbeChannel >= LedChannel.All.Length))
                Effect = LightingEffect.Static;
        }

        /// <summary>Copies every field into a preallocated destination without cloning.</summary>
        internal void CopyTo(LightingPlan destination)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            destination.Effect = Effect;
            destination.Color = Color;
            destination.Brightness = Brightness;
            destination.Selected[0] = Selected[0];
            destination.Selected[1] = Selected[1];
            destination.Selected[2] = Selected[2];
            destination.Selected[3] = Selected[3];
            destination.Orders[0] = Orders[0];
            destination.Orders[1] = Orders[1];
            destination.Orders[2] = Orders[2];
            destination.Orders[3] = Orders[3];
            destination.ProbeChannel = ProbeChannel;
            destination.ProbeLane = ProbeLane;
            destination.Revision = Revision;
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

        /// <summary>
        /// Real-time renderer: writes into four preallocated frames and buffers.
        /// The bytes and orders match Build(plan, elapsedMilliseconds), but the
        /// steady-state call allocates nothing.
        /// </summary>
        public static void RenderInto(LightingPlan plan, double elapsedMilliseconds, LedFrame[] destination)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (destination == null) throw new ArgumentNullException("destination");
            if (destination.Length != LedChannel.All.Length) throw new ArgumentException("需要四个预分配通道帧。", "destination");
            for (int i = 0; i < destination.Length; i++)
            {
                LedFrame frame = destination[i];
                if (frame == null || frame.Channel != LedChannel.Get(i) || frame.Data == null)
                    throw new ArgumentException("帧缓冲与通道不匹配。", "destination");
            }
            plan.Normalize();
            if (plan.Effect == LightingEffect.LaneProbe)
            {
                for (int i = 0; i < destination.Length; i++)
                {
                    LedFrame frame = destination[i];
                    frame.SetOrder("RGB");
                    if (i == plan.ProbeChannel)
                        FrameEncoder.FillLaneProbe(frame.Data, frame.Channel.LedCount, plan.ProbeLane, 0xFF);
                    else
                        Array.Clear(frame.Data, 0, frame.Data.Length);
                }
                return;
            }

            int breathingLevel = 0;
            if (plan.Effect == LightingEffect.Breathing)
            {
                double seconds = elapsedMilliseconds / 1000.0;
                double wave = 0.10 + 0.90 * (0.5 - 0.5 * Math.Cos(2.0 * Math.PI * seconds / BreathPeriodSeconds));
                breathingLevel = (int)Math.Round(plan.Brightness * wave, MidpointRounding.AwayFromZero);
            }
            double rainbowHue = (elapsedMilliseconds / 1000.0 * RainbowDegreesPerSecond) % 360.0;
            for (int i = 0; i < destination.Length; i++)
            {
                LedFrame frame = destination[i];
                string order = plan.Orders[i];
                frame.SetOrder(order);
                if (!plan.Selected[i] || plan.Effect == LightingEffect.Off)
                {
                    Array.Clear(frame.Data, 0, frame.Data.Length);
                    continue;
                }
                switch (plan.Effect)
                {
                    case LightingEffect.Breathing:
                        FrameEncoder.FillSolid(frame.Data, frame.Channel.LedCount, plan.Color, breathingLevel, order);
                        break;
                    case LightingEffect.Rainbow:
                        FrameEncoder.FillRainbow(frame.Data, frame.Channel.LedCount, rainbowHue, plan.Brightness, order);
                        break;
                    default:
                        FrameEncoder.FillSolid(frame.Data, frame.Channel.LedCount, plan.Color, plan.Brightness, order);
                        break;
                }
            }
        }
    }

    /// <summary>Four channel frames and their byte buffers, allocated once per worker.</summary>
    public sealed class LightingFrameBuffer
    {
        private readonly LedFrame[] _frames;
        private readonly List<LedFrame> _view;

        public LightingFrameBuffer()
        {
            _frames = new LedFrame[LedChannel.All.Length];
            for (int i = 0; i < _frames.Length; i++)
            {
                LedChannel channel = LedChannel.Get(i);
                _frames[i] = new LedFrame(channel, LightingSettings.DefaultOrderFor(i), new byte[channel.PayloadLength]);
            }
            _view = new List<LedFrame>(_frames);
        }

        public IList<LedFrame> View { get { return _view; } }

        public void Render(LightingPlan plan, double elapsedMilliseconds)
        {
            LightingRenderer.RenderInto(plan, elapsedMilliseconds, _frames);
        }
    }
}

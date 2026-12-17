using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MaxsunRgb;

// Dependency-free verification harness for the colour engine and both device
// boundaries. It never opens a real USB interface. Build against MaxsunRgb-cli.exe.
internal static partial class Verification
{
    private static int _passed;
    private static readonly List<string> Failures = new List<string>();

    private static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string temp = Path.Combine(Path.GetTempPath(), "maxsun-rgb-verify-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Run("colour orders / 6 permutations, inverse and payload allocation", TestColorOrders);
            Run("brightness, breathing, rainbow and probe renderer", TestRendering);
            Run("v1 migration, v2 round trip and atomic save", delegate { TestSettings(temp); });
            Run("LedController fake transport: exact staged batch and register addresses", TestControllerBatch);
            Run("LedController rejects malformed input and never commits a failed stage", TestControllerErrors);
            Run("LightingRuntime initial batch, disable, refresh, animation and coalescing", TestRuntimeTransitions);
            Run("LightingRuntime disconnect/reconnect, failure retry and single writer", TestRuntimeRecovery);
            Run("CLI help/status/validation without device side effects", TestCliBasics);
            Run("CLI apply ephemeral and saved overrides", delegate { TestCliApply(temp); });
            Run("CLI calibrate observed order, retry, cancel and failures", delegate { TestCliCalibrate(temp); });
            Run("reusable renderer matches builder for every effect and order", TestReusableRendererMatches);
            Run("steady-state animation frames allocate no managed memory", TestRenderAllocationFree);
            Run("steady-state controller refresh allocates no managed memory", TestControllerAllocationFree);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { }
        }
        Console.WriteLine();
        Console.WriteLine("TOTAL passed=" + _passed + " failed=" + Failures.Count);
        foreach (string failure in Failures) Console.WriteLine("FAILED: " + failure);
        return Failures.Count == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try { test(); _passed++; Console.WriteLine("PASS  " + name); }
        catch (Exception ex) { Failures.Add(name + " :: " + ex.Message); Console.WriteLine("FAIL  " + name + " :: " + ex.Message); }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Eq<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception(message + " expected=" + expected + " actual=" + actual);
    }

    private static string Hex(byte[] bytes)
    {
        StringBuilder sb = new StringBuilder(bytes.Length * 2);
        for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("X2"));
        return sb.ToString();
    }

    private static bool AllZero(byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++) if (bytes[i] != 0) return false;
        return true;
    }

    private static void WaitUntil(Func<bool> predicate, string what, int timeoutMs = 5000)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            if (predicate()) return;
            Thread.Sleep(15);
        }
        throw new Exception("timed out: " + what);
    }

    private static void TestColorOrders()
    {
        Color logical = Color.FromArgb(0x31, 0x5A, 0xC8);
        List<string> seen = new List<string>();
        foreach (string order in LedColorOrder.All)
        {
            Eq(3, order.Length, "order length");
            Assert(LedColorOrder.IsValid(order), "valid order " + order);
            byte[] physical = LedColorOrder.MapPixel(49, 90, 200, order);
            byte[] expectedPhysical = new byte[3];
            for (int slot = 0; slot < 3; slot++)
            {
                char lane = order[slot];
                expectedPhysical[slot] = lane == 'R' ? (byte)49 : (lane == 'G' ? (byte)90 : (byte)200);
            }
            Eq(Hex(expectedPhysical), Hex(physical), "mapped physical bytes " + order);
            byte r, g, b;
            LedColorOrder.ReadPixel(physical[0], physical[1], physical[2], order, out r, out g, out b);
            Assert(r == 49 && g == 90 && b == 200, "inverse " + order);
            seen.Add(Hex(physical));

            byte[] analog = FrameEncoder.EncodeSolid(LedChannel.Get(2), logical, 100, order);
            Eq(3, analog.Length, "analog single-zone payload");
            Eq(Hex(physical), Hex(analog), "analog RGB payload " + order + " actual=" + Hex(analog));
            byte[] argb = FrameEncoder.EncodeSolid(LedChannel.Get(0), logical, 100, order);
            Eq(384, argb.Length, "ARGB payload includes all 128 LEDs");
            for (int led = 0; led < 128; led++)
            {
                byte[] slot = new byte[3];
                Buffer.BlockCopy(argb, led * 3, slot, 0, 3);
                Eq(Hex(physical), Hex(slot), "LED " + led + " order " + order);
            }
            byte[] bgr = FrameEncoder.EncodeSolid(LedChannel.Get(1), logical, 100, order);
            Eq(384, bgr.Length, "second ARGB payload");
        }
        Eq(6, seen.Distinct().Count(), "all six orders distinct for asymmetric colour");

        foreach (string bad in new string[] { null, "", "RGBR", "RRG", "rgb", "XYZ", "RG" })
        {
            Assert(!LedColorOrder.IsValid(bad), "invalid order accepted: " + bad);
            bool rejected = false;
            try { LedColorOrder.WritePixel(new byte[3], 0, 1, 2, 3, bad); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, "WritePixel accepted " + bad);
        }
        bool threw = false;
        byte rr, gg, bb;
        try { LedColorOrder.ReadPixel(1, 2, 3, "RGB", out rr, out gg, out bb); }
        catch (Exception) { threw = true; }
        Eq(false, threw, "valid ReadPixel unexpectedly failed");
    }

    private static void TestRendering()
    {
        LedChannel ch = LedChannel.Get(0);
        Eq(0, FrameEncoder.ClampPercent(-1), "clamp low");
        Eq(100, FrameEncoder.ClampPercent(101), "clamp high");
        Eq(50, FrameEncoder.ClampPercent(50), "clamp unchanged");
        byte[] scaled = FrameEncoder.EncodeSolid(ch, Color.FromArgb(255, 128, 1), 50, "RGB");
        Eq("804001", Hex(scaled.Take(3).ToArray()), "50 percent rounding");
        byte[] dim = FrameEncoder.EncodeSolid(ch, Color.FromArgb(0xFF, 0x80, 0x40), 0, "RGB");
        Assert(AllZero(dim), "zero brightness is black");
        Eq(384, dim.Length, "fully allocated black buffer");

        LightingPlan solid = new LightingPlan();
        solid.Color = Color.FromArgb(0xFF, 0x80, 0x00);
        solid.Brightness = 50;
        solid.Selected = new[] { true, false, false, false };
        solid.Orders = new[] { "RBG", "GRB", "RGB", "BGR" };
        List<LedFrame> frames = LightingRenderer.Build(solid, 9999);
        Eq(4, frames.Count, "one frame per physical output");
        for (int i = 0; i < 4; i++)
        {
            Eq(i, frames[i].Channel.Index, "channel order");
            Eq(solid.Orders[i], frames[i].Order, "frame reports its channel order");
            if (i == 0)
                Eq(Hex(FrameEncoder.EncodeSolid(ch, solid.Color, 50, "RBG")), Hex(frames[i].Data), "selected channel");
            else
            {
                Assert(AllZero(frames[i].Data), "disabled channel must be explicit black: " + i);
                Assert(!Object.ReferenceEquals(solid, frames[i].Data), "buffer alias");
            }
        }
        frames[0].Data[0] ^= 0xFF;
        Assert(frames[0].Data[0] != 0 || solid.Color.R == 0, "frame buffer should be independent");
        List<LedFrame> again = LightingRenderer.Build(solid, 9999);
        Eq(Hex(FrameEncoder.EncodeSolid(ch, solid.Color, 50, "RBG")), Hex(again[0].Data), "build returns fresh data");

        solid.Effect = LightingEffect.Off;
        frames = LightingRenderer.Build(solid, 0);
        foreach (LedFrame f in frames) Assert(AllZero(f.Data), "off must black all channels");

        solid.Effect = LightingEffect.Static;
        solid.Color = Color.FromArgb(0xFF, 0xFF, 0xFF);
        solid.Brightness = 100;
        solid.Selected = new[] { true, true, true, true };
        solid.Orders = new[] { "RGB", "GRB", "BGR", "RBG" };
        solid.Effect = LightingEffect.Breathing;
        List<LedFrame> slow0 = LightingRenderer.Build(solid, 0);
        List<LedFrame> slowHalf = LightingRenderer.Build(solid, LightingRenderer.BreathPeriodSeconds * 500.0);
        List<LedFrame> slowFull = LightingRenderer.Build(solid, LightingRenderer.BreathPeriodSeconds * 1000.0);
        Eq(26, (int)slow0[0].Data[0], "breathing minimum scales white by ten percent with rounding");
        Eq(255, (int)slowHalf[0].Data[0], "breathing peak is requested brightness");
        Eq(26, (int)slowFull[0].Data[0], "breathing returns to quiet point");
        for (int i = 0; i < slow0.Count; i++)
        {
            Eq("1A1A1A", Hex(slow0[i].Data.Take(3).ToArray()), "breathing dim white maps evenly regardless of order " + i);
        }
        solid.Color = Color.FromArgb(0xFF, 0x80, 0x20);
        List<LedFrame> breathColor = LightingRenderer.Build(solid, 0);
        Eq("1A0D03", Hex(breathColor[0].Data.Take(3).ToArray()), "breathing dim colour mapped by RGB order");
        Eq("0D1A03", Hex(breathColor[1].Data.Take(3).ToArray()), "breathing dim colour mapped by GRB order");
        Eq("1A030D", Hex(breathColor[3].Data.Take(3).ToArray()), "breathing dim colour mapped by RBG order");
        solid.Color = Color.FromArgb(0xFF, 0xFF, 0xFF);

        solid.Effect = LightingEffect.Rainbow;
        solid.Brightness = 0;
        foreach (byte value in LightingRenderer.Build(solid, 777)[0].Data) Eq((byte)0, value, "rainbow zero brightness");
        solid.Brightness = 100;
        List<LedFrame> rain0 = LightingRenderer.Build(solid, 0);
        List<LedFrame> rainLater = LightingRenderer.Build(solid, 300);
        Assert(!rain0[0].Data.SequenceEqual(rainLater[0].Data), "rainbow must animate");
        Eq("FF0000", Hex(rain0[0].Data.Take(3).ToArray()), "rainbow starts red in RGB");
        Eq("00FF00", Hex(rain0[1].Data.Take(3).ToArray()), "GRB maps logical red first byte to green physical slot");
        for (int i = 0; i < 128; i++)
        {
            byte r, g, b;
            LedColorOrder.ReadPixel(rainLater[0].Data[i * 3], rainLater[0].Data[i * 3 + 1], rainLater[0].Data[i * 3 + 2], "RGB", out r, out g, out b);
            byte r2, g2, b2;
            LedColorOrder.ReadPixel(rainLater[1].Data[i * 3], rainLater[1].Data[i * 3 + 1], rainLater[1].Data[i * 3 + 2], "GRB", out r2, out g2, out b2);
            Assert(r == r2 && g == g2 && b == b2, "rainbow logical colour changed by order at LED " + i);
        }

        for (int channel = 0; channel < 4; channel++)
        {
            for (int lane = 0; lane < 3; lane++)
            {
                LightingPlan probe = new LightingPlan();
                probe.Effect = LightingEffect.LaneProbe;
                probe.ProbeChannel = channel;
                probe.ProbeLane = lane;
                probe.Color = Color.White;
                probe.Brightness = 100;
                probe.Selected = new[] { true, true, true, true };
                List<LedFrame> result = LightingRenderer.Build(probe, 123);
                Eq(4, result.Count, "probe always clears other channels");
                for (int i = 0; i < 4; i++)
                {
                    if (i != channel)
                    {
                        Eq(i, result[i].Channel.Index, "probe black channel identity");
                        Assert(AllZero(result[i].Data), "probe must explicitly black channel " + i + " while probing " + channel);
                    }
                    else
                    {
                        Eq("RGB", result[i].Order, "raw probe has no order remapping");
                        byte[] d = result[i].Data;
                        Eq(result[i].Channel.PayloadLength, d.Length, "probe payload length");
                        for (int pos = 0; pos < d.Length; pos++)
                            Eq((byte)(pos % 3 == lane ? 0xFF : 0x00), d[pos], "raw probe channel " + channel + " lane " + lane + " byte " + pos);
                    }
                }
            }
        }
    }

    private static void TestSettings(string temp)
    {
        string legacy = "# v1\nColor=81CFFE\nBrightness=100\nMode=静态\nColorOrder=RBG\nChannels=0,1\n";
        LightingSettings v1 = LightingSettings.Parse(legacy.Split(new[] { '\n' }, StringSplitOptions.None));
        Eq("RBG", v1.Orders[0], "legacy selected channel0 migrated");
        Eq("RBG", v1.Orders[1], "legacy selected channel1 migrated");
        Eq("RGB", v1.Orders[2], "legacy unused channel2 keeps default");
        Eq("RGB", v1.Orders[3], "legacy unused channel3 keeps default");
        Eq(true, v1.Selected[0], "legacy selection0");
        Eq(true, v1.Selected[1], "legacy selection1");
        Eq(false, v1.Selected[2], "legacy selection2");
        Eq(false, v1.Calibrated[0], "legacy calibration unverified");
        Eq(100, v1.Brightness, "legacy brightness");
        Eq("81CFFE", v1.Color.R.ToString("X2") + v1.Color.G.ToString("X2") + v1.Color.B.ToString("X2"), "legacy colour");

        LightingSettings s = LightingSettings.CreateDefault();
        s.Effect = LightingEffect.Breathing;
        s.Color = Color.FromArgb(0x12, 0x34, 0x56);
        s.Brightness = 37;
        s.Selected = new[] { false, true, false, true };
        s.Orders = new[] { "RBG", "GRB", "BGR", "GBR" };
        s.Calibrated = new[] { false, true, false, true };
        s.ScanTutorialSeen = true;
        string path = Path.Combine(temp, "roundtrip.ini");
        s.Save(path);
        Assert(!File.Exists(path + ".tmp"), "atomic save should remove temporary");
        byte[] raw = File.ReadAllBytes(path);
        Assert(!(raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF), "config should be BOM-free UTF-8");
        string text = File.ReadAllText(path, Encoding.UTF8);
        Assert(text.Contains("Version=2"), "version written");
        Assert(!text.Contains("ColorOrder="), "legacy shared key not written");
        LightingSettings loaded = LightingSettings.Load(path);
        Eq(2, loaded.Version, "version reloaded");
        Eq(LightingEffect.Breathing, loaded.Effect, "effect reloaded");
        Eq(37, loaded.Brightness, "brightness reloaded");
        Eq("123456", loaded.Color.R.ToString("X2") + loaded.Color.G.ToString("X2") + loaded.Color.B.ToString("X2"), "colour reloaded");
        for (int i = 0; i < 4; i++)
        {
            Eq(s.Selected[i], loaded.Selected[i], "selected reload " + i);
            Eq(s.Orders[i], loaded.Orders[i], "order reload " + i);
            Eq(s.Calibrated[i], loaded.Calibrated[i], "calibrated reload " + i);
        }
        Eq(true, loaded.ScanTutorialSeen, "tutorial flag reload");

        s.Brightness = 88;
        s.Orders[1] = "BGR";
        s.Calibrated[1] = false;
        s.Save(path);
        LightingSettings again = LightingSettings.Load(path);
        Eq(88, again.Brightness, "replace existing config");
        Eq("BGR", again.Orders[1], "replace preserves latest order");
        Eq(false, again.Calibrated[1], "manual order clears calibration marker");
        Assert(!File.Exists(path + ".tmp"), "replace leaves no temp file");
        Assert(File.ReadAllText(path, Encoding.UTF8).Contains("Order1=BGR"), "serialized order visible");

        LightingSettings invalid = LightingSettings.Parse(new[] { "Version=2", "Order0=ZZZ", "Calibrated1=notabool", "Brightness=900", "Order2=xyz" });
        Eq("RBG", invalid.Orders[0], "invalid explicit order resets default");
        Eq(false, invalid.Calibrated[1], "invalid bool ignored");
        Eq(100, invalid.Brightness, "clamped brightness on parse");
        Eq("RGB", invalid.Orders[2], "invalid order on unused port resets default");
        string corrupt = Path.Combine(temp, "missing.ini");
        Eq("RBG", LightingSettings.Load(corrupt).Orders[0], "missing config uses defaults");
        Eq("58D7FF", LightingSettings.Load(corrupt).Color.R.ToString("X2") + LightingSettings.Load(corrupt).Color.G.ToString("X2") + LightingSettings.Load(corrupt).Color.B.ToString("X2"), "default preview colour");
        File.WriteAllText(corrupt, "Version=garbage\nColor=nope\nBrightness=nope\n");
        Eq("RBG", LightingSettings.Load(corrupt).Orders[0], "malformed values fall back individually");
    }

    private static void TestControllerBatch()
    {
        ControllerBatchAssertions();
    }

    private sealed class StubDevice { }

    private sealed class WriteRecord
    {
        public ushort Address;
        public byte[] Data;
    }

    private sealed class FakeTransport : ILedTransport
    {
        public readonly List<WriteRecord> Writes = new List<WriteRecord>();
        public readonly List<ushort> Reads = new List<ushort>();
        public int Opens;
        public int Disposes;
        private bool _open;
        public ushort? FailWriteAddress;
        public ushort? FailReadAddress;
        public string Path { get { return "FAKE-ENE-0CF2-7750"; } }
        public bool IsOpen { get { return _open; } }
        public string LastError { get; private set; }
        public bool Open(out string error)
        {
            Opens++;
            _open = true;
            error = null;
            return true;
        }
        public byte[] Read(ushort register, int length)
        {
            Reads.Add(register);
            if (FailReadAddress.HasValue && FailReadAddress.Value == register)
            {
                LastError = "synthetic read failure";
                return null;
            }
            return new byte[length];
        }
        public bool Write(ushort register, byte[] data)
        {
            WriteRecord record = new WriteRecord();
            record.Address = register;
            record.Data = (byte[])data.Clone();
            Writes.Add(record);
            if (FailWriteAddress.HasValue && FailWriteAddress.Value == register)
            {
                LastError = "synthetic write failure";
                return false;
            }
            return true;
        }
        public void Dispose() { _open = false; Disposes++; }
    }

    private sealed class LedControllerTestsLegacy
    {
    }
}

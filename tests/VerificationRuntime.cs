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

// Fake-boundary tests. No test in this file opens WinUSB or writes to hardware.
internal static partial class Verification
{
    private static readonly ushort[] PayloadStart = { 0xE300, 0xE480, 0xE600, 0xE603 };
    private static readonly ushort[] CommitAddresses = { 0xE02F, 0xE03F, 0xE04F, 0xE05F };

    private static void ControllerBatchAssertions()
    {
        FakeTransport transport = new FakeTransport();
        int factories = 0;
        using (LedController controller = new LedController(delegate { factories++; return transport; }))
        {
            controller.SettleMilliseconds = 0;
            List<string> logs = new List<string>();
            controller.Log = delegate(string s) { logs.Add(s); };
            string error;
            Assert(!controller.Connected, "new controller must not be connected");
            Assert(!controller.WriteFrames(LightAllChannels()), "write before connect must fail without transport traffic");
            Eq(0, transport.Writes.Count, "no bytes before connect");
            Assert(controller.Connect(out error), "fake transport should open: " + error);
            Eq(1, factories, "one transport constructed");
            Assert(controller.Connected, "controller Connected");
            Eq("FAKE-ENE-0CF2-7750", controller.DevicePath, "device path");
            Assert(controller.Connect(out error), "Connect is idempotent while already open");
            Eq(1, factories, "idempotent Connect does not construct a second transport");
            Eq(1, transport.Opens, "idempotent Connect does not reopen the transport");
            transport.Writes.Clear();
            transport.Reads.Clear();

            List<LedFrame> frames = LightingRenderer.Build(FullPlan(), 0);
            Eq(4, frames.Count, "batch has all four outputs");
            Assert(controller.WriteFrames(frames), "valid fake batch succeeds: " + String.Join(" | ", logs.ToArray()));
            Eq(30, transport.Writes.Count, "ten payload writes, sixteen config writes and four commits");
            Eq(15, transport.Reads.Count, "eleven handshake reads plus one sync read per output");
            ushort[] handshake = { 0xB500, 0x4000, 0x4001, 0x0244, 0xE0A1, 0xE7A1, 0xE0A2, 0xE0A4, 0xE0A6, 0xE0A8, 0xE0AA };
            for (int i = 0; i < handshake.Length; i++) Eq(handshake[i], transport.Reads[i], "handshake register " + i);

            int w = 0;
            int[] chunksPerFrame = new int[frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                LedFrame frame = frames[i];
                int expectedChunks = (frame.Data.Length + LedController.TransferChunkBytes - 1) / LedController.TransferChunkBytes;
                chunksPerFrame[i] = expectedChunks;
                Eq(0xE0A2, transport.Reads[handshake.Length + i], "sync read before frame " + i);
                int offset = 0;
                for (int c = 0; c < expectedChunks; c++)
                {
                    WriteRecord rec = transport.Writes[w++];
                    int count = Math.Min(LedController.TransferChunkBytes, frame.Data.Length - offset);
                    Eq((ushort)(frame.Channel.LedAddress + offset), rec.Address, "payload address frame " + i + " chunk " + c);
                    Eq(count, rec.Data.Length, "payload length frame " + i + " chunk " + c);
                    Eq(Hex(Slice(frame.Data, offset, count)), Hex(rec.Data), "payload bytes frame " + i + " chunk " + c);
                    offset += count;
                }
            }
            Eq(10, w, "payload write count");

            for (int i = 0; i < frames.Count; i++)
            {
                LedChannel ch = frames[i].Channel;
                ushort[] cfg = { ch.ModeAddress, ch.SpeedAddress, ch.DirectionAddress, ch.BrightnessAddress };
                byte[] cfgValue = { 0x01, 0x00, 0x00, 0x00 };
                for (int j = 0; j < cfg.Length; j++)
                {
                    WriteRecord rec = transport.Writes[w++];
                    Eq(cfg[j], rec.Address, "config address " + ch.Name + " item " + j);
                    Eq(1, rec.Data.Length, "config is one byte");
                    Eq(cfgValue[j], rec.Data[0], "config value " + ch.Name + " item " + j);
                }
            }
            for (int i = 0; i < frames.Count; i++)
            {
                WriteRecord rec = transport.Writes[w++];
                Eq(CommitAddresses[i], rec.Address, "commit address output " + i);
                Eq("01", Hex(rec.Data), "commit is one byte 0x01");
            }
            Eq(30, w, "verified every write in order");
            // Staging precedes all config writes and config writes precede any latch.
            Eq(PayloadStart[0], transport.Writes[0].Address, "first staged output");
            Eq(LedChannel.All[0].ModeAddress, transport.Writes[10].Address, "first config after all staging");
            Eq(LedChannel.All[0].CommitAddress, transport.Writes[26].Address, "first commit after all configuration");
            Assert(transport.Writes[26].Address != 0xE02F + 0x1000, "no legacy broadcast sentinel is used");

            transport.Writes.Clear();
            transport.Reads.Clear();
            Assert(controller.ApplySolid(2, Color.FromArgb(255, 0, 0), 100, "RGB"), "single analog output succeeds");
            Eq(6, transport.Writes.Count, "single channel: one payload, four config, one commit");
            Eq(0xE600, transport.Writes[0].Address, "single payload start");
            Eq("FF0000", Hex(transport.Writes[0].Data), "raw RGB single-zone bytes");
            Eq(0xE04F, transport.Writes[5].Address, "single commit address");

            transport.Writes.Clear();
            Assert(controller.WriteFrames(new List<LedFrame>()), "empty batch is a successful no-op");
            Eq(0, transport.Writes.Count, "empty batch has no traffic");
            ExpectArgumentException(delegate { controller.WriteFrames(new List<LedFrame> { frames[0], frames[0] }); }, "duplicate channel in batch");
            Eq(0, transport.Writes.Count, "duplicate batch is rejected before any traffic");

            controller.Disconnect();
            Assert(!controller.Connected, "Disconnect clears Connected");
            Eq(1, transport.Disposes, "Disconnect disposes physical transport");
            Assert(!controller.WriteFrames(frames), "disconnected controller refuses a valid batch");
            Eq(0, transport.Writes.Count, "no traffic while disconnected");
            Assert(controller.Connect(out error), "reopen after Disconnect: " + error);
            Eq(2, factories, "reopen asks the factory for a fresh transport");
            Eq(2, transport.Opens, "reopen reaches Open again");
        }
        Eq(2, transport.Disposes, "reopened transport is disposed on controller Dispose");
    }

    private static void TestControllerErrors()
    {
        LedFrame[] sample = new LedFrame[] { sampleFrame() };
        FakeTransport failing = new FakeTransport();
        failing.FailWriteAddress = 0xE4E0;
        LedController stalled = new LedController(delegate { return failing; });
        stalled.SettleMilliseconds = 0;
        string err;
        Assert(stalled.Connect(out err), "connect for write-failure case");
        List<LedFrame> frames = LightingRenderer.Build(FullPlan(), 0);
        Assert(!stalled.WriteFrames(frames), "second chunk of second ARGB fails");
        // Four chunks of output 1, then one good chunk and one failed chunk of output 2.
        Eq(6, failing.Writes.Count, "staging stops at failed second ARGB chunk");
        Eq(0xE4E0, failing.Writes[5].Address, "failed chunk address");
        for (int i = 0; i < failing.Writes.Count; i++)
        {
            WriteRecord rec = failing.Writes[i];
            Assert(rec.Address < 0xE020 || rec.Address > 0xE05F, "no config or commit after failed stage");
            Assert(rec.Address < 0xE600, "did not continue to later outputs");
        }
        failing.FailWriteAddress = null;
        failing.Writes.Clear();
        Assert(stalled.WriteFrames(frames), "same controller recovers after transport write failure");
        Eq(30, failing.Writes.Count, "complete retry includes all stages and commits");
        stalled.Dispose();
        Assert(!stalled.WriteFrames(frames), "disposed controller refuses writes");
        Assert(!stalled.Connect(out err), "disposed controller refuses reconnect");
        Assert(err != null && err.Length > 0, "disposed Connect reports error");

        FakeTransport readFailure = new FakeTransport();
        readFailure.FailReadAddress = 0xE0A8;
        LedController unreadable = new LedController(delegate { return readFailure; });
        unreadable.SettleMilliseconds = 0;
        Assert(unreadable.Connect(out err), "connect for read-failure case");
        Assert(!unreadable.WriteFrames(frames), "handshake read failure aborts batch");
        Eq(0, readFailure.Writes.Count, "no write when a handshake read fails");
        unreadable.Dispose();

        FakeTransport validationTransport = new FakeTransport();
        LedController strict = new LedController(delegate { return validationTransport; });
        strict.SettleMilliseconds = 0;
        Assert(strict.Connect(out err), "connect for validation cases");
        validationTransport.Writes.Clear();
        ExpectArgumentException(delegate { strict.WriteFrames(null); }, "null frame list");
        ExpectArgumentException(delegate { strict.WriteFrames(new List<LedFrame> { frames[0], frames[0] }); }, "duplicate channel in batch");
        ExpectArgumentException(delegate { strict.WriteFrames(new List<LedFrame> { null }); }, "null frame entry");
        ExpectArgumentException(delegate { strict.WriteFrames(new List<LedFrame> { new LedFrame(LedChannel.All[0], "RGB", new byte[3]) }); }, "short frame constructor");
        ExpectArgumentException(delegate { new LedFrame(LedChannel.All[0], "ZZZ", new byte[LedChannel.All[0].PayloadLength]); }, "bad order constructor");
        ExpectArgumentException(delegate { strict.WriteFrames(new List<LedFrame> { new LedFrame(LedChannel.All[0], "RGB", new byte[1]) }); }, "wrong frame length");
        ExpectArgumentException(delegate { strict.ApplySolid(-1, Color.Red, 100, "RGB"); }, "negative channel");
        ExpectArgumentException(delegate { strict.ApplySolid(4, Color.Red, 100, "RGB"); }, "channel out of range");
        Eq(0, validationTransport.Writes.Count, "malformed input never reaches transport");
        Eq(0, validationTransport.Reads.Count, "malformed input does not even start handshake");
        strict.Dispose();
    }

    private static void ExpectArgumentException(Action action, string what)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("expected ArgumentException for " + what);
    }

    private static LedFrame sampleFrame()
    {
        return new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], Color.Red, 100, "RGB"));
    }

    private static LightingPlan FullPlan()
    {
        LightingPlan p = new LightingPlan();
        p.Revision = 1;
        p.Selected = new[] { true, true, true, true };
        p.Orders = new[] { "RBG", "GRB", "RGB", "BGR" };
        p.Color = Color.FromArgb(0x12, 0x34, 0x56);
        p.Brightness = 77;
        p.Effect = LightingEffect.Static;
        return p;
    }

    private static LedFrame[] FramesOf(LightingPlan plan, double elapsed)
    {
        return LightingRenderer.Build(plan, elapsed).ToArray();
    }

    private static LedFrame[] LightAllChannels()
    {
        return FramesOf(FullPlan(), 0);
    }

    private static byte[] Slice(byte[] data, int offset, int count)
    {
        byte[] result = new byte[count];
        Buffer.BlockCopy(data, offset, result, 0, count);
        return result;
    }

    private static void AssertFrameEquals(LedFrame expected, LedFrame actual, string what)
    {
        Eq(expected.Channel.Index, actual.Channel.Index, what + " channel index");
        Eq(expected.Order, actual.Order, what + " order");
        Eq(expected.Data.Length, actual.Data.Length, what + " payload length");
        Eq(Hex(expected.Data), Hex(actual.Data), what + " payload");
    }

    private static void AssertFramesEqual(IList<LedFrame> expected, IList<LedFrame> actual, string what)
    {
        Eq(expected.Count, actual.Count, what + " frame count");
        for (int i = 0; i < expected.Count; i++) AssertFrameEquals(expected[i], actual[i], what + " frame " + i);
    }

    private static void AssertAllZero(IList<LedFrame> frames, string what)
    {
        for (int i = 0; i < frames.Count; i++)
            for (int j = 0; j < frames[i].Data.Length; j++)
                if (frames[i].Data[j] != 0) throw new Exception(what + " expected black at frame " + i + " byte " + j);
    }

    private static void TestRuntimeTransitions()
    {
        FakeLedDevice device = new FakeLedDevice();
        LogSink logs = new LogSink();
        using (LightingRuntime rt = new LightingRuntime(delegate { return device; }))
        {
            rt.Log += logs.Add;
            bool callbackConnected = false;
            rt.ConnectionChanged += delegate(bool state, string message) { if (state) callbackConnected = true; };
            rt.Start();
            Thread.Sleep(80);
            Eq(0, device.Attempts, "no device attempt without a plan");

            LightingPlan p1 = new LightingPlan();
            p1.Revision = 1;
            p1.Selected = new[] { true, true, false, false };
            p1.Orders = new[] { "RBG", "GRB", "RGB", "RGB" };
            p1.Color = Color.FromArgb(0xFF, 0x80, 0x00);
            p1.Brightness = 100;
            rt.SetPlan(p1);
            WaitUntil(delegate { return device.SuccessfulWrites >= 1 && rt.IsConnected; }, 2000, "initial plan batch");
            Snap first = device.GetSnapshot(0);
            Eq(4, first.Frames.Length, "first batch writes every output once");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RBG", FrameEncoder.EncodeSolid(LedChannel.All[0], p1.Color, 100, "RBG")), first.Frames[0], "initial ARGB1");
            AssertFrameEquals(new LedFrame(LedChannel.All[1], "GRB", FrameEncoder.EncodeSolid(LedChannel.All[1], p1.Color, 100, "GRB")), first.Frames[1], "initial ARGB2");
            for (int i = 2; i < 4; i++) Assert(AllZero(first.Frames[i].Data), "initially unselected output explicitly black: " + i);
            Assert(callbackConnected, "ConnectionChanged reported connected");
            // Mutating the caller's object after SetPlan must not alter the queued snapshot.
            p1.Selected[0] = false;
            p1.Color = Color.Black;

            LightingPlan p2 = new LightingPlan();
            p2.Revision = 2;
            p2.Selected = new[] { true, false, false, false };
            p2.Orders = new[] { "RGB", "GRB", "RGB", "RGB" };
            p2.Color = Color.FromArgb(0, 0x80, 0xFF);
            p2.Brightness = 50;
            rt.SetPlan(p2);
            WaitUntil(delegate { return device.SuccessfulWrites >= 2; }, 1500, "static plan transition");
            Snap second = device.GetSnapshot(1);
            Eq(2, second.Frames.Length, "disable transition sends new active output plus newly disabled output");
            Eq(0, second.Frames[0].Channel.Index, "new active first");
            Eq(1, second.Frames[1].Channel.Index, "newly disabled second");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], p2.Color, 50, "RGB")), second.Frames[0], "new static active");
            Assert(AllZero(second.Frames[1].Data), "newly disabled ARGB2 is rendered black");
            Eq("GRB", second.Frames[1].Order, "disabled frame still uses its remembered order");

            WaitUntil(delegate { return device.SuccessfulWrites >= 3; }, 1800, "one-second static refresh");
            Thread.Sleep(60);
            Snap refresh = device.GetSnapshot(2);
            Eq(1, refresh.Frames.Length, "steady static refresh only retransmits enabled output");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], p2.Color, 50, "RGB")), refresh.Frames[0], "static refresh frame");

            LightingPlan p3 = new LightingPlan();
            p3.Revision = 3;
            p3.Selected = new[] { false, true, false, false };
            p3.Orders = new[] { "RBG", "GRB", "RGB", "RGB" };
            p3.Effect = LightingEffect.Rainbow;
            p3.Brightness = 100;
            int beforeAnim = device.SuccessfulWrites;
            rt.SetPlan(p3);
            WaitUntil(delegate { return device.SuccessfulWrites >= beforeAnim + 6; }, 1800, "rainbow animation ticks");
            Snap anim0 = device.GetSnapshot(beforeAnim);
            Eq(2, anim0.Frames.Length, "animation transition writes newly active output plus newly disabled output");
            Assert(AllZero(anim0.Frames[0].Data), "old ARGB1 black on switch to animation on ARGB2");
            Assert(!AllZero(anim0.Frames[1].Data), "new animated output nonblack");
            Eq("GRB", anim0.Frames[1].Order, "animation frame mapped with per-output order");
            HashSet<string> colors = new HashSet<string>();
            for (int i = beforeAnim + 1; i < beforeAnim + 6; i++)
            {
                Snap tick = device.GetSnapshot(i);
                Eq(1, tick.Frames.Length, "steady animation only sends active output");
                Eq(1, tick.Frames[0].Channel.Index, "animation output id");
                Eq("GRB", tick.Frames[0].Order, "animation tick order");
                Assert(!AllZero(tick.Frames[0].Data), "animation tick is lit");
                colors.Add(Hex(tick.Frames[0].Data));
            }
            Assert(colors.Count >= 2, "animated frames differ over time");
            Assert(logs.Contains("已应用 静态 #FF8000 · 亮度 100% · ARGB 1[RBG]，ARGB 2[GRB]"), "first apply logged");
            Assert(logs.Contains("已应用 静态 #0080FF · 亮度 50% · ARGB 1[RGB]"), "transition logged");
            Assert(logs.Contains("已应用 流光 · 亮度 100% · ARGB 2[GRB]"), "animation logged once");
        }
        Assert(device.IsDisposed, "runtime disposes controller on Dispose");
        Assert(device.StageFailure == null, "no stage failure under normal runtime");

        // Two SetPlan calls before Start coalesce to the latest snapshot only.
        FakeLedDevice coalescing = new FakeLedDevice();
        using (LightingRuntime rt = new LightingRuntime(delegate { return coalescing; }))
        {
            LightingPlan red = new LightingPlan();
            red.Revision = 1;
            red.Selected = new[] { true, false, false, false };
            red.Orders = new[] { "RGB", "RGB", "RGB", "RGB" };
            red.Color = Color.FromArgb(0xFF, 0, 0);
            LightingPlan blue = red.Clone();
            blue.Revision = 2;
            blue.Color = Color.FromArgb(0, 0, 0xFF);
            rt.SetPlan(red);
            rt.SetPlan(blue);
            rt.Start();
            WaitUntil(delegate { return coalescing.SuccessfulWrites >= 1; }, 1500, "coalesced apply");
            Thread.Sleep(120);
            Eq(1, coalescing.SuccessfulWrites, "only newest desired state is written");
            Snap snap = coalescing.GetSnapshot(0);
            Eq(4, snap.Frames.Length, "first batch still explicitly clears every output");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], blue.Color, 100, "RGB")), snap.Frames[0], "coalesced latest blue wins");
        }
    }

    private static void TestRuntimeRecovery()
    {
        FakeLedDevice device = new FakeLedDevice();
        LogSink logs = new LogSink();
        using (LightingRuntime rt = new LightingRuntime(delegate { return device; }))
        {
            rt.Log += logs.Add;
            LightingPlan plan = new LightingPlan();
            plan.Revision = 11;
            plan.Selected = new[] { true, false, false, false };
            plan.Orders = new[] { "RGB", "RGB", "RGB", "RGB" };
            plan.Color = Color.FromArgb(0xE0, 0, 0);
            rt.SetPlan(plan);
            rt.Start();
            WaitUntil(delegate { return device.SuccessfulWrites >= 1 && rt.IsConnected; }, 2000, "connected runtime");
            rt.Disconnect();
            WaitUntil(delegate { return !rt.IsConnected && !device.Connected; }, 1500, "runtime explicit disconnect");
            int attemptsWhileIdle = device.Attempts;
            Thread.Sleep(160);
            Eq(attemptsWhileIdle, device.Attempts, "no device traffic while disconnected");
            int successesBefore = device.SuccessfulWrites;
            rt.Connect();
            WaitUntil(delegate { return device.Connected && rt.IsConnected && device.SuccessfulWrites >= successesBefore + 1; }, 2000, "runtime explicit reconnect");
            Snap reopen = device.LastSuccessful();
            Eq(4, reopen.Frames.Length, "reconnect rewrites every output once to establish known state");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], plan.Color, 100, "RGB")), reopen.Frames[0], "reconnected active frame");
            for (int i = 1; i < 4; i++) Assert(AllZero(reopen.Frames[i].Data), "reconnected inactive output black " + i);
            Assert(logs.Contains("已连接 FAKE-LED-RUNTIME"), "initial connect log");
            Assert(logs.Contains("已重新连接 FAKE-LED-RUNTIME"), "explicit reconnect log");
        }
        Assert(device.IsDisposed, "runtime disposes after disconnect cycle");

        FakeLedDevice faulty = new FakeLedDevice();
        LogSink retryLogs = new LogSink();
        faulty.FailOnAttempt = 1;
        using (LightingRuntime rt = new LightingRuntime(delegate { return faulty; }))
        {
            rt.Log += retryLogs.Add;
            LightingPlan red = new LightingPlan();
            red.Revision = 21;
            red.Selected = new[] { true, false, false, false };
            red.Orders = new[] { "RGB", "RGB", "RGB", "RGB" };
            red.Color = Color.FromArgb(0xCC, 0, 0);
            rt.SetPlan(red);
            rt.Start();
            WaitUntil(delegate { return faulty.SuccessfulWrites >= 1 && rt.IsConnected && retryLogs.Contains("已重新连接 FAKE-LED-RUNTIME"); }, 4500, "automatic retry after failed write");
            Assert(faulty.Attempts >= 2, "first write failed and second attempt happened");
            Snap failed = faulty.GetSnapshot(0);
            Snap recovered = faulty.GetSnapshot(1);
            Eq(4, failed.Frames.Length, "failed first batch contained full state");
            Eq(4, recovered.Frames.Length, "retry batch re-establishes full state");
            AssertFrameEquals(new LedFrame(LedChannel.All[0], "RGB", FrameEncoder.EncodeSolid(LedChannel.All[0], red.Color, 100, "RGB")), recovered.Frames[0], "retry writes desired active color");
            for (int i = 1; i < 4; i++) Assert(AllZero(recovered.Frames[i].Data), "retry inactive output black " + i);
            Assert(faulty.DisconnectCalls >= 1, "failed write disconnects device");
            Assert(faulty.Connects >= 2, "runtime reconnects through same controller");
            Assert(retryLogs.Contains("本次输出未完整确认，正在重新连接控制器。"), "failed write logged");
            Assert(retryLogs.Contains("已重新连接 FAKE-LED-RUNTIME"), "automatic reconnect logged");
            WaitUntil(delegate { return faulty.SuccessfulWrites >= 3; }, 2200, "worker keeps refreshing after recovery");
        }
        Assert(faulty.IsDisposed, "runtime still owns disposal after recoverable failure");

        // A transport that never opens must fail closed and keep retrying without any writes.
        FakeLedDevice absent = new FakeLedDevice();
        absent.ConnectSucceeds = false;
        LogSink absentLogs = new LogSink();
        using (LightingRuntime rt = new LightingRuntime(delegate { return absent; }))
        {
            rt.Log += absentLogs.Add;
            LightingPlan p = new LightingPlan();
            p.Revision = 1;
            rt.SetPlan(p);
            rt.Start();
            WaitUntil(delegate { return absent.Connects >= 1; }, 1800, "initial connect failure recorded");
            Assert(!rt.IsConnected, "failed connect does not report connected");
            Assert(rt.ConnectionMessage.Contains("自动重试"), "failed connect reports retry state: " + rt.ConnectionMessage);
            Assert(absentLogs.Contains("连接尚未就绪："), "connect failure logged");
            Eq(0, absent.Attempts, "no batches when connection is unavailable");
        }
    }

    private static void WaitUntil(Func<bool> condition, int timeoutMilliseconds, string what)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds >= timeoutMilliseconds) throw new Exception("timed out waiting for " + what);
            Thread.Sleep(5);
        }
    }

    private sealed class LogSink
    {
        private readonly List<string> _lines = new List<string>();
        public void Add(string message) { lock (_lines) _lines.Add(message); }
        public bool Contains(string fragment)
        {
            lock (_lines)
            {
                for (int i = 0; i < _lines.Count; i++) if (_lines[i].Contains(fragment)) return true;
                return false;
            }
        }
        public override string ToString()
        {
            lock (_lines) return String.Join(" | ", _lines.ToArray());
        }
    }

    private sealed class Snap
    {
        public int Attempt;
        public bool Success;
        public LedFrame[] Frames;
    }

    private sealed class FakeLedDevice : ILedDevice
    {
        private readonly object _gate = new object();
        private readonly List<Snap> _snapshots = new List<Snap>();
        private bool _connected;
        private bool _disposed;
        public bool ConnectSucceeds = true;
        public int FailOnAttempt = 0;
        public int FailNextWrites = 0;
        public int Attempts;
        public int SuccessfulWrites;
        public int Connects;
        public int DisconnectCalls;
        public int DisposeCalls;
        public string StageFailure;
        public Action<string> Log { get; set; }
        public string DevicePath { get { return "FAKE-LED-RUNTIME"; } }
        public bool Connected { get { lock (_gate) return _connected; } }
        public bool IsDisposed { get { lock (_gate) return _disposed; } }

        public bool Connect(out string error)
        {
            lock (_gate)
            {
                Connects++;
                if (_disposed) { error = "fake already disposed"; return false; }
                if (!ConnectSucceeds) { error = "synthetic controller unavailable"; return false; }
                if (_connected) { error = "synthetic transport already open"; return false; }
                _connected = true;
                error = null;
                return true;
            }
        }

        public bool WriteFrames(IList<LedFrame> frames)
        {
            lock (_gate)
            {
                Attempts++;
                Snap snap = new Snap();
                snap.Attempt = Attempts;
                snap.Frames = new LedFrame[frames.Count];
                for (int i = 0; i < frames.Count; i++)
                    snap.Frames[i] = new LedFrame(frames[i].Channel, frames[i].Order, (byte[])frames[i].Data.Clone());
                _snapshots.Add(snap);
                if (_disposed || !_connected) { StageFailure = "write while closed/disposed at attempt " + Attempts; return false; }
                if (FailOnAttempt == Attempts) { StageFailure = null; return false; }
                if (FailNextWrites > 0)
                {
                    FailNextWrites--;
                    return false;
                }
                SuccessfulWrites++;
                snap.Success = true;
                return true;
            }
        }

        public void Disconnect()
        {
            lock (_gate)
            {
                DisconnectCalls++;
                _connected = false;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                DisposeCalls++;
                _disposed = true;
                _connected = false;
            }
        }

        public Snap GetSnapshot(int index)
        {
            lock (_gate) return _snapshots[index];
        }

        public Snap LastSuccessful()
        {
            lock (_gate)
            {
                for (int i = _snapshots.Count - 1; i >= 0; i--) if (_snapshots[i].Success) return _snapshots[i];
                throw new Exception("fake has no successful snapshot");
            }
        }
    }
}

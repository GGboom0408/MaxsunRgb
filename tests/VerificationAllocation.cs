using System;
using System.Collections.Generic;
using System.Drawing;
using MaxsunRgb;

// The allocation assertions use a real CLR allocation counter rather than a
// timing estimate. Run alone on this thread; all helpers are warmed up first.
internal static partial class Verification
{
    private static void TestReusableRendererMatches()
    {
        LightingEffect[] effects =
        {
            LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Rainbow,
            LightingEffect.Off, LightingEffect.LaneProbe
        };
        double[] ticks = { 0.0, 137.0, 999.0, LightingRenderer.BreathPeriodSeconds * 500.0 };
        int cases = 0;
        foreach (LightingEffect effect in effects)
        {
            for (int lane = 0; lane < (effect == LightingEffect.LaneProbe ? 3 : 1); lane++)
            {
                foreach (string order in LedColorOrder.All)
                {
                    foreach (double elapsed in ticks)
                    {
                        LightingPlan plan = new LightingPlan();
                        plan.Effect = effect;
                        plan.Color = Color.FromArgb(0x31, 0x5A, 0xC8);
                        plan.Brightness = 73;
                        plan.Selected = new[] { true, true, false, true };
                        plan.Orders = new[] { order, "GRB", "RGB", "BGR" };
                        plan.ProbeChannel = 1;
                        plan.ProbeLane = lane;
                        List<LedFrame> expected = LightingRenderer.Build(plan, elapsed);
                        LightingFrameBuffer buffer = new LightingFrameBuffer();
                        foreach (LedFrame frame in buffer.View) Fill(frame.Data, 0xA5);
                        buffer.Render(plan, elapsed);
                        for (int i = 0; i < 4; i++)
                        {
                            Eq(expected[i].Order, buffer.View[i].Order, "order effect=" + effect + " ch=" + i);
                            Eq(Hex(expected[i].Data), Hex(buffer.View[i].Data), "pixels effect=" + effect + " order=" + order + " elapsed=" + elapsed + " ch=" + i);
                        }
                        cases++;
                    }
                }
            }
        }
        Assert(cases == 168, "unexpected render case count " + cases);
    }

    private static void TestRenderAllocationFree()
    {
        LightingPlan plan = new LightingPlan();
        plan.Color = Color.FromArgb(0x31, 0x5A, 0xC8);
        plan.Brightness = 73;
        plan.Effect = LightingEffect.Rainbow;
        plan.Selected = new[] { true, true, true, false };
        plan.Orders = new[] { "RBG", "GRB", "BGR", "RGB" };
        LightingFrameBuffer buffer = new LightingFrameBuffer();
        buffer.Render(plan, 0);
        for (int i = 0; i < 200; i++) buffer.Render(plan, i * 16.0);

        foreach (LightingEffect effect in new[] { LightingEffect.Static, LightingEffect.Breathing, LightingEffect.Rainbow, LightingEffect.LaneProbe, LightingEffect.Off })
        {
            plan.Effect = effect;
            buffer.Render(plan, 0);
            for (int i = 0; i < 200; i++) buffer.Render(plan, i * 16.0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++) buffer.Render(plan, i * 16.0);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Eq(0L, allocated, "managed bytes allocated by " + effect + " (500 frames)");
        }
    }

    private static void TestControllerAllocationFree()
    {
        AllocationNeutralTransport transport = new AllocationNeutralTransport();
        LedController controller = new LedController(delegate { return transport; });
        controller.SettleMilliseconds = 0;
        string error;
        Assert(controller.Connect(out error), "fake connect: " + error);
        try
        {
            LightingPlan plan = new LightingPlan();
            plan.Color = Color.FromArgb(0x31, 0x5A, 0xC8);
            plan.Brightness = 73;
            plan.Effect = LightingEffect.Breathing;
            plan.Selected = new[] { true, true, true, true };
            plan.Orders = new[] { "RBG", "GRB", "BGR", "RGB" };
            LightingFrameBuffer buffer = new LightingFrameBuffer();
            for (int i = 0; i < 40; i++)
            {
                buffer.Render(plan, i * 16.0);
                Assert(controller.WriteFrames(buffer.View), "warm-up frame write failed");
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                buffer.Render(plan, i * 16.0);
                Assert(controller.WriteFrames(buffer.View), "measured frame write failed");
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Eq(0L, allocated, "managed bytes allocated by 100 controller refreshes");
            Assert(transport.Writes > 1000, "fake did not observe all register writes");
        }
        finally { controller.Dispose(); }
    }

    private static void Fill(byte[] destination, byte value)
    {
        for (int i = 0; i < destination.Length; i++) destination[i] = value;
    }

    // Deliberately allocation-free: returns cached zero storage for every read
    // length used by LedController. Its write count proves real traffic happened.
    private sealed class AllocationNeutralTransport : ILedTransport, IReadScratchTransport
    {
        private static readonly byte[] Z1 = new byte[1];
        private static readonly byte[] Z2 = new byte[2];
        private static readonly byte[] Z5 = new byte[5];
        private static readonly byte[] Z8 = new byte[8];
        private bool _open;
        public int Writes;
        public string Path { get { return "ALLOCATION-NEUTRAL-FAKE"; } }
        public bool IsOpen { get { return _open; } }
        public string LastError { get { return null; } }
        public bool Open(out string error) { Writes = 0; _open = true; error = null; return true; }
        public byte[] Read(ushort register, int length) { return ReadReusable(register, length); }
        public byte[] ReadReusable(ushort register, int length)
        {
            if (!_open) return null;
            if (length == 1) return Z1;
            if (length == 2) return Z2;
            if (length == 5) return Z5;
            if (length == 8) return Z8;
            return null;
        }
        public bool Write(ushort register, byte[] data) { Writes++; return _open; }
        public void Dispose() { _open = false; }
    }
}

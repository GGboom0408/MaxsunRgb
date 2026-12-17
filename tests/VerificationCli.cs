using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using MaxsunRgb;

// CLI tests inject FakeLedDevice, so even --apply and --calibrate never touch USB.
internal static partial class Verification
{
    private static int RunCli(string[] args, Func<ILedDevice> factory, string settingsPath, string input, StringWriter stdout, StringWriter stderr)
    {
        return Cli.Run(args, stdout, stderr, factory, settingsPath, new StringReader(input ?? String.Empty),
            delegate { return new string[0]; });
    }

    private static void TestCliBasics()
    {
        StringWriter output = new StringWriter();
        StringWriter error = new StringWriter();
        int calls = 0;
        Func<ILedDevice> factory = delegate { calls++; return new FakeLedDevice(); };
        string missing = Path.Combine(Path.GetTempPath(), "maxsun-rgb-no-such-" + Guid.NewGuid().ToString("N") + ".ini");

        Eq(0, RunCli(new[] { "--version" }, factory, missing, "", output, error), "--version exit");
        Assert(output.ToString().Contains("1.1.1"), "--version text");
        Eq("", error.ToString(), "--version stderr");
        output = new StringWriter(); error = new StringWriter();
        Eq(0, RunCli(new[] { "--help" }, factory, missing, "", output, error), "--help exit");
        Assert(output.ToString().Contains("--calibrate") && output.ToString().Contains("--apply"), "--help lists commands");
        Assert(output.ToString().Contains("--preview"), "--help explains GUI preview mode");
        Eq(0, calls, "informational commands never construct a device");

        output = new StringWriter(); error = new StringWriter();
        Eq(0, RunCli(new[] { "--status" }, factory, missing, "", output, error), "--status missing file exit");
        string status = output.ToString();
        Assert(status.Contains("#58D7FF") && status.Contains("静态") && status.Contains("RBG") && status.Contains("起始值/未实测"), "default status text: " + status);
        Eq("", error.ToString(), "status missing file stderr");
        Eq(0, calls, "status is offline");

        output = new StringWriter(); error = new StringWriter();
        Eq(0, Cli.Run(new[] { "--list" }, output, error, factory, missing, new StringReader(""), delegate { return new[] { "Z:\\fake-usb-one", "Z:\\fake-usb-two" }; }), "--list exit");
        Assert(output.ToString().Contains("Z:\\fake-usb-one") && output.ToString().Contains("Z:\\fake-usb-two"), "list prints candidate paths");
        Eq(0, calls, "list uses injected candidate enumerator only");

        string[][] invalid = new string[][]
        {
            new string[0],
            new[] { "--bogus" },
            new[] { "--status", "--unknown" },
            new[] { "--status", "--settings" },
            new[] { "--apply", "--channel", "0" },
            new[] { "--apply", "--channel", "5" },
            new[] { "--apply", "--channel", "x" },
            new[] { "--apply", "--channel" },
            new[] { "--apply", "--color", "FFF" },
            new[] { "--apply", "--color", "GG0000" },
            new[] { "--apply", "--effect", "disco" },
            new[] { "--apply", "--brightness", "-1" },
            new[] { "--apply", "--brightness", "101" },
            new[] { "--apply", "--brightness", "50.5" },
            new[] { "--apply", "--brightness" },
            new[] { "--apply", "--order", "RRG" },
            new[] { "--apply", "--unknown" },
            new[] { "--apply", "--channel", "1", "--color", "FF8000", "--save", "--settings" },
            new[] { "--calibrate" },
            new[] { "--calibrate", "--channel", "1", "--observed", "RRG" },
            new[] { "--calibrate", "--channel", "1", "--observed", "RGBX" },
            new[] { "--calibrate", "--channel", "1", "--observed" }
        };
        for (int i = 0; i < invalid.Length; i++)
        {
            output = new StringWriter(); error = new StringWriter();
            int code = RunCli(invalid[i], factory, missing, "", output, error);
            Eq(1, code, "usage rejection case " + i + " args=" + String.Join(" ", invalid[i]));
            Assert(error.ToString().Length > 0, "usage error printed for case " + i);
            Eq("", output.ToString(), "no success output for invalid case " + i);
            Eq(0, calls, "invalid arguments never construct a device, case " + i);
        }
    }

    private static void SaveApplyFixture(string path)
    {
        LightingSettings s = LightingSettings.CreateDefault();
        s.Selected = new[] { true, false, false, false };
        s.Orders[0] = "RBG";
        s.Calibrated[0] = true;
        s.Color = Color.FromArgb(0x33, 0x44, 0x55);
        s.Brightness = 80;
        s.Effect = LightingEffect.Static;
        s.Save(path);
    }

    private static void TestCliApply(string temp)
    {
        string dir = Path.Combine(temp, "cli-apply");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "settings.ini");
        SaveApplyFixture(path);
        string original = File.ReadAllText(path, Encoding.UTF8);

        // 1. All overrides in this call are ephemeral: no --save means byte-identical config.
        FakeLedDevice d1 = new FakeLedDevice();
        int calls1 = 0;
        StringWriter stdout = new StringWriter(); StringWriter stderr = new StringWriter();
        int code = RunCli(new[] { "--apply", "--channel", "1", "--color", "FF8000", "--brightness", "50", "--order", "GRB", "--settings", path },
            delegate { calls1++; return d1; }, path, "", stdout, stderr);
        Eq(0, code, "ephemeral apply exit: " + stderr.ToString());
        Eq(1, calls1, "apply constructs one device"); Eq(1, d1.SuccessfulWrites, "apply writes once"); Assert(d1.IsDisposed, "CLI disposes after apply");
        Eq(original, File.ReadAllText(path, Encoding.UTF8), "ephemeral apply must not rewrite config");
        Snap a1 = d1.GetSnapshot(0);
        Eq(1, a1.Frames.Length, "--channel only sends the selected output");
        AssertFrameEquals(new LedFrame(LedChannel.All[0], "GRB", FrameEncoder.EncodeSolid(LedChannel.All[0], Color.FromArgb(0xFF, 0x80, 0x00), 50, "GRB")), a1.Frames[0], "ephemeral explicit channel1 overrides");
        Assert(stdout.ToString().Contains("已应用：静态 #FF8000 · 亮度 50% · ARGB 1[GRB]"), "apply summary: " + stdout.ToString());
        Eq("", stderr.ToString(), "successful apply stderr");

        // 2. Another channel uses its own saved order and color, still without saving.
        FakeLedDevice d2 = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--channel", "2", "--brightness", "25", "--settings", path },
            delegate { return d2; }, path, "", stdout, stderr);
        Eq(0, code, "ephemeral channel2 exit: " + stderr.ToString());
        Snap a2 = d2.GetSnapshot(0);
        Eq(1, a2.Frames.Length, "channel2 only one frame");
        AssertFrameEquals(new LedFrame(LedChannel.All[1], "RBG", FrameEncoder.EncodeSolid(LedChannel.All[1], Color.FromArgb(0x33, 0x44, 0x55), 25, "RBG")), a2.Frames[0], "channel2 inherits stored settings");
        Eq(original, File.ReadAllText(path, Encoding.UTF8), "channel2 ephemeral did not rewrite config");
        Assert(stdout.ToString().Contains("ARGB 2[RBG]"), "output names selected channel2");

        // 3. Saved overrides take effect only after a confirmed write.
        FakeLedDevice d3 = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--color", "112233", "--effect", "breathing", "--brightness", "25", "--order", "BGR", "--save", "--settings", path },
            delegate { return d3; }, path, "", stdout, stderr);
        Eq(0, code, "saved override exit: " + stderr.ToString());
        Eq(1, d3.SuccessfulWrites, "saved override written once"); Assert(d3.IsDisposed, "saved apply disposes device");
        Snap a3 = d3.GetSnapshot(0);
        Eq(4, a3.Frames.Length, "no --channel sends all four from saved selection");
        AssertFrameEquals(new LedFrame(LedChannel.All[0], "BGR", FrameEncoder.EncodeSolid(LedChannel.All[0], Color.FromArgb(0x11, 0x22, 0x33), 3, "BGR")), a3.Frames[0], "breathing starts at 10 percent of software brightness");
        for (int i = 1; i < 4; i++) Assert(AllZero(a3.Frames[i].Data), "unselected output black in CLI batch " + i);
        LightingSettings saved = LightingSettings.Load(path);
        Eq(LightingEffect.Breathing, saved.Effect, "saved effect");
        Eq(25, saved.Brightness, "saved brightness");
        Eq("112233", ColorHex(saved.Color), "saved color");
        Eq(true, saved.Selected[0], "stored selection remains enabled channel0");
        Eq(false, saved.Selected[1], "stored selection remains disabled channel1");
        Eq("BGR", saved.Orders[0], "saved manual order channel0");
        Eq(false, saved.Calibrated[0], "manual order is marked unverified");
        Assert(stdout.ToString().Contains("设置已保存"), "saved confirmation printed");
        Assert(stdout.ToString().Contains("已应用：呼吸"), "saved apply summary");
        Eq("", stderr.ToString(), "saved success stderr");

        // 4. --channel is temporary even with --save; --order only changes that channel.
        FakeLedDevice d4 = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--channel", "2", "--order", "GBR", "--save", "--settings", path },
            delegate { return d4; }, path, "", stdout, stderr);
        Eq(0, code, "save channel2 order exit: " + stderr.ToString());
        Snap a4 = d4.GetSnapshot(0);
        Eq(1, a4.Frames.Length, "channel2 one frame");
        AssertFrameEquals(new LedFrame(LedChannel.All[1], "GBR", FrameEncoder.EncodeSolid(LedChannel.All[1], Color.FromArgb(0x11, 0x22, 0x33), 3, "GBR")), a4.Frames[0], "channel2 saved order used immediately");
        LightingSettings saved2 = LightingSettings.Load(path);
        Eq(true, saved2.Selected[0], "--channel save does not disable stored channel0");
        Eq(false, saved2.Selected[1], "--channel save does not enable stored channel1");
        Eq("GBR", saved2.Orders[1], "channel2 manual order persisted");
        Eq(false, saved2.Calibrated[1], "channel2 calibration flag cleared");
        Eq("BGR", saved2.Orders[0], "other channel order untouched");
        Eq("112233", ColorHex(saved2.Color), "global color untouched");
        Eq(LightingEffect.Breathing, saved2.Effect, "global effect untouched");

        // 5. Connect failure leaves even a --save request untouched and returns exit 2.
        string cpath = Path.Combine(dir, "connect-fail.ini"); SaveApplyFixture(cpath);
        string cbefore = File.ReadAllText(cpath, Encoding.UTF8);
        FakeLedDevice off = new FakeLedDevice(); off.ConnectSucceeds = false;
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--color", "AABBCC", "--save", "--settings", cpath }, delegate { return off; }, cpath, "", stdout, stderr);
        Eq(2, code, "connect failure exit code"); Eq(0, off.Attempts, "no writes after failed connect"); Assert(off.IsDisposed, "failed connect device disposed");
        Eq("", stdout.ToString(), "connect failure prints no applied confirmation");
        Assert(stderr.ToString().Contains("无法连接控制器"), "connect failure message");
        Eq(cbefore, File.ReadAllText(cpath, Encoding.UTF8), "connect failure must not save");

        // 6. Incomplete write returns exit 3, never persists --save, and is not retried through a second device.
        string wpath = Path.Combine(dir, "write-fail.ini"); SaveApplyFixture(wpath);
        string wbefore = File.ReadAllText(wpath, Encoding.UTF8);
        FakeLedDevice partial = new FakeLedDevice(); partial.FailOnAttempt = 1;
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--effect", "rainbow", "--color", "AABBCC", "--save", "--settings", wpath }, delegate { return partial; }, wpath, "", stdout, stderr);
        Eq(3, code, "write failure exit code"); Eq(1, partial.Attempts, "CLI does not silently retry an unconfirmed batch"); Eq(0, partial.SuccessfulWrites, "write acknowledged as failed");
        Assert(partial.IsDisposed, "failed write device disposed");
        Eq("", stdout.ToString(), "write failure prints no applied confirmation");
        Assert(stderr.ToString().Contains("写入未完整确认"), "write failure message");
        Eq(wbefore, File.ReadAllText(wpath, Encoding.UTF8), "write failure must not save");

        // 7. A successful device write followed by save failure must be reported honestly as exit 5.
        string directoryConfig = Path.Combine(dir, "config-is-a-directory");
        Directory.CreateDirectory(directoryConfig);
        FakeLedDevice written = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--apply", "--color", "AABBCC", "--save", "--settings", directoryConfig }, delegate { return written; }, directoryConfig, "", stdout, stderr);
        Eq(5, code, "post-write save failure exit code"); Eq(1, written.SuccessfulWrites, "device already received valid light command before save failure"); Assert(written.IsDisposed, "device disposed after save failure");
        Assert(stdout.ToString().Contains("已应用："), "stdout reports lighting already applied");
        Assert(stderr.ToString().Contains("灯光已输出，但保存设置失败"), "stderr explicitly states output happened before save failure: " + stderr.ToString());
        Assert(!stdout.ToString().Contains("设置已保存"), "no false save confirmation");

        // Status reflects the persisted overrides but requires no device.
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--status", "--settings", path }, delegate { throw new Exception("status must not request device"); }, path, "", stdout, stderr);
        Eq(0, code, "status exit"); Eq("", stderr.ToString(), "status stderr");
        Assert(stdout.ToString().Contains("#112233") && stdout.ToString().Contains("呼吸") && stdout.ToString().Contains("BGR"), "status shows saved color effect and order: " + stdout.ToString());
        Assert(stdout.ToString().Contains("ARGB 1") && stdout.ToString().Contains("启用") && stdout.ToString().Contains("ARGB 2") && stdout.ToString().Contains("关闭"), "status shows per-channel selection");
    }

    private static string ColorHex(Color c)
    {
        return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    private static string FreshConfig(string path)
    {
        LightingSettings.CreateDefault().Save(path);
        return File.ReadAllText(path, Encoding.UTF8);
    }

    private static void AssertRawProbe(Snap snap, int channelIndex, int lane, string what)
    {
        Eq(4, snap.Frames.Length, what + " explicitly includes all outputs");
        for (int i = 0; i < snap.Frames.Length; i++)
        {
            LedFrame f = snap.Frames[i];
            Eq(i, f.Channel.Index, what + " frame identity " + i);
            if (i != channelIndex)
            {
                Assert(AllZero(f.Data), what + " non-probe output black " + i);
                continue;
            }
            Eq("RGB", f.Order, what + " raw probe bypasses order mapping");
            Eq(f.Channel.PayloadLength, f.Data.Length, what + " payload length");
            for (int pos = 0; pos < f.Data.Length; pos++)
            {
                byte expected = (byte)(pos % 3 == lane ? 0xFF : 0x00);
                if (f.Data[pos] != expected) throw new Exception(what + " lane " + lane + " byte " + pos + " expected " + expected + " actual " + f.Data[pos]);
            }
        }
    }

    private static void TestCliCalibrate(string temp)
    {
        string dir = Path.Combine(temp, "cli-calibrate");
        Directory.CreateDirectory(dir);

        // 1. Three raw probes answer R, B, G -> physical order RBG, then normal lighting restored.
        string path1 = Path.Combine(dir, "interactive.ini");
        string original1 = FreshConfig(path1);
        FakeLedDevice d1 = new FakeLedDevice(); int calls1 = 0;
        StringWriter stdout = new StringWriter(); StringWriter stderr = new StringWriter();
        int code = RunCli(new[] { "--calibrate", "--channel", "2", "--settings", path1 }, delegate { calls1++; return d1; }, path1, "R\nB\nG\n", stdout, stderr);
        Eq(0, code, "interactive calibrate exit: " + stderr.ToString());
        Eq(1, calls1, "calibrate constructs one device"); Assert(d1.IsDisposed, "calibrate disposes device");
        Eq(4, d1.Attempts, "three probes plus one normal restore"); Eq(4, d1.SuccessfulWrites, "all calibration writes confirmed");
        AssertRawProbe(d1.GetSnapshot(0), 1, 0, "interactive probe byte1");
        AssertRawProbe(d1.GetSnapshot(1), 1, 1, "interactive probe byte2");
        AssertRawProbe(d1.GetSnapshot(2), 1, 2, "interactive probe byte3");
        LightingSettings expected1 = LightingSettings.CreateDefault();
        expected1.Orders[1] = "RBG"; expected1.Calibrated[1] = true;
        AssertFramesEqual(Lightlit(expected1), d1.GetSnapshot(3).Frames, "interactive calibrate restores updated normal lighting");
        LightingSettings saved1 = LightingSettings.Load(path1);
        Eq("RBG", saved1.Orders[1], "interactive calibrated order saved");
        Eq(true, saved1.Calibrated[1], "interactive calibrated marker saved");
        Eq("RBG", saved1.Orders[0], "other output order unchanged");
        Eq(false, saved1.Calibrated[0], "other output calibration unchanged");
        Eq(100, saved1.Brightness, "unrelated brightness unchanged");
        Eq("58D7FF", ColorHex(saved1.Color), "unrelated color unchanged");
        Assert(stdout.ToString().Contains("物理字节 R → B → G"), "observed mapping printed: " + stdout.ToString());
        Assert(stdout.ToString().Contains("已恢复当前灯效"), "restore confirmation printed");
        Eq("", stderr.ToString(), "successful calibrate stderr");

        // 2. Invalid and duplicate answers are rejected without moving to the next probe.
        string path2 = Path.Combine(dir, "retry.ini"); string original2 = FreshConfig(path2);
        FakeLedDevice d2 = new FakeLedDevice(); calls1 = 0;
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--calibrate", "--channel", "2", "--settings", path2 }, delegate { calls1++; return d2; }, path2, "X\nR\nR\nB\nB\nG\n", stdout, stderr);
        Eq(0, code, "calibrate after retry exit: " + stderr.ToString());
        Eq(4, d2.Attempts, "retries do not cause extra LED probes");
        AssertRawProbe(d2.GetSnapshot(1), 1, 1, "probe byte2 after duplicate answers still raw lane2");
        AssertRawProbe(d2.GetSnapshot(2), 1, 2, "probe byte3 after duplicate answers still raw lane3");
        Assert(stderr.ToString().Contains("请输入 R"), "invalid answer rejected: " + stderr.ToString());
        Assert(stderr.ToString().Contains("三路应各不相同"), "duplicate observation rejected: " + stderr.ToString());
        LightingSettings saved2 = LightingSettings.Load(path2);
        Eq("RBG", saved2.Orders[1], "retry calibration result saved"); Eq(true, saved2.Calibrated[1], "retry calibrated marker");

        // 3. One-shot observed order with Chinese colour words is parsed before any USB traffic.
        string path3 = Path.Combine(dir, "observed.ini"); FreshConfig(path3);
        FakeLedDevice d3 = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--calibrate", "--channel", "2", "--observed", "蓝,红,绿", "--settings", path3 }, delegate { return d3; }, path3, "", stdout, stderr);
        Eq(0, code, "observed calibrate exit: " + stderr.ToString());
        Eq(4, d3.Attempts, "observed mode sends the same three raw probes and restore");
        AssertRawProbe(d3.GetSnapshot(0), 1, 0, "observed probe byte1");
        AssertRawProbe(d3.GetSnapshot(1), 1, 1, "observed probe byte2");
        AssertRawProbe(d3.GetSnapshot(2), 1, 2, "observed probe byte3");
        LightingSettings saved3 = LightingSettings.Load(path3);
        Eq("BRG", saved3.Orders[1], "blue observed first maps physical lane1 to B");
        Eq(true, saved3.Calibrated[1], "observed calibrated marker");
        Assert(stdout.ToString().Contains("物理字节 B → R → G"), "observed mapping printed: " + stdout.ToString());
        Eq("", stderr.ToString(), "observed success stderr");

        // 4. EOF pauses/cancels calibration: no save and a normal restore clears the probe bytes.
        string path4 = Path.Combine(dir, "eof.ini"); string original4 = FreshConfig(path4);
        FakeLedDevice d4 = new FakeLedDevice();
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--calibrate", "--channel", "2", "--settings", path4 }, delegate { return d4; }, path4, "R\n", stdout, stderr);
        Eq(4, code, "EOF is cancellation exit code"); Eq(3, d4.Attempts, "two probes reached then one abort restore"); Eq(3, d4.SuccessfulWrites, "abort restore confirmed");
        AssertRawProbe(d4.GetSnapshot(0), 1, 0, "EOF probe byte1");
        AssertRawProbe(d4.GetSnapshot(1), 1, 1, "EOF probe byte2");
        LightingPlan originalPlan4 = LightingSettings.CreateDefault().ToPlan(1);
        AssertFramesEqual(LightingRenderer.Build(originalPlan4, 0), d4.GetSnapshot(2).Frames, "EOF restores original normal effect");
        Eq(original4, File.ReadAllText(path4, Encoding.UTF8), "EOF leaves saved config byte-identical");
        Assert(stderr.ToString().Contains("输入已结束"), "EOF cancellation explained");
        Assert(!stdout.ToString().Contains("已写入"), "EOF prints no saved message");

        // 5. Failed second probe is never followed by a third probe; abort restore runs once.
        string path5 = Path.Combine(dir, "probe-write-fail.ini"); string original5 = FreshConfig(path5);
        FakeLedDevice d5 = new FakeLedDevice(); d5.FailOnAttempt = 2;
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--calibrate", "--channel", "2", "--observed", "RBG", "--settings", path5 }, delegate { return d5; }, path5, "", stdout, stderr);
        Eq(3, code, "probe write failure exit code"); Eq(3, d5.Attempts, "probe1, failed probe2, abort restore only"); Eq(2, d5.SuccessfulWrites, "probe1 and abort restore confirmed");
        AssertRawProbe(d5.GetSnapshot(0), 1, 0, "failed sequence first probe");
        Eq(false, d5.GetSnapshot(1).Success, "second attempt is recorded as failed");
        LightingPlan originalPlan5 = LightingSettings.CreateDefault().ToPlan(1);
        AssertFramesEqual(LightingRenderer.Build(originalPlan5, 0), d5.GetSnapshot(2).Frames, "probe write failure restores original normal effect");
        Eq(original5, File.ReadAllText(path5, Encoding.UTF8), "probe write failure saves nothing");
        Assert(stderr.ToString().Contains("校色探针写入未完整确认"), "probe write failure message");
        Assert(!stdout.ToString().Contains("已写入"), "failed probe sequence never claims saved");
        Assert(d5.IsDisposed, "probe write failure disposes device");

        // 6. Connection failure: exit 2, no probe writes, no config change.
        string path6 = Path.Combine(dir, "connect-fail.ini"); string original6 = FreshConfig(path6);
        FakeLedDevice d6 = new FakeLedDevice(); d6.ConnectSucceeds = false; int calls6 = 0;
        stdout = new StringWriter(); stderr = new StringWriter();
        code = RunCli(new[] { "--calibrate", "--channel", "2", "--observed", "RBG", "--settings", path6 }, delegate { calls6++; return d6; }, path6, "", stdout, stderr);
        Eq(2, code, "calibrate connect failure exit code"); Eq(1, calls6, "connect failure constructs one device"); Eq(0, d6.Attempts, "no probe writes after failed connect"); Assert(d6.IsDisposed, "connect-failed calibration disposes device");
        Assert(stderr.ToString().Contains("无法连接控制器"), "calibrate connect error message"); Eq("", stdout.ToString(), "failed connect prints no calibration progress");
        Eq(original6, File.ReadAllText(path6, Encoding.UTF8), "calibrate connect failure saves nothing");
    }

    private static List<LedFrame> Lightlit(LightingSettings settings)
    {
        return LightingRenderer.Build(settings.ToPlan(1), 0);
    }
}

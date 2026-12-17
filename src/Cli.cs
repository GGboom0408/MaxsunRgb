using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace MaxsunRgb
{
    /// <summary>
    /// Scriptable front end. It uses the same per-channel settings, mapper and
    /// controller batch as the desktop app; --calibrate only accepts a mapping
    /// from the human who can actually see the LEDs.
    /// </summary>
    public static class Cli
    {
        private static int Main(string[] args)
        {
            return Run(args);
        }

        public const int ExitOk = 0;
        public const int ExitUsage = 1;
        public const int ExitConnect = 2;
        public const int ExitWrite = 3;
        public const int ExitCancelled = 4;
        public const int ExitIo = 5;

        public static int Run(string[] args)
        {
            return Run(args, Console.Out, Console.Error, delegate { return new LedController(); },
                null, Console.In, delegate { return WinUsbDevice.FindCandidatePaths(); });
        }

        public static int Run(string[] args, TextWriter output, TextWriter error,
            Func<ILedDevice> deviceFactory, string defaultSettingsPath,
            TextReader input, Func<string[]> listPaths)
        {
            if (args == null || args.Length == 0) return PrintUsage(error, ExitUsage);
            if (output == null) output = TextWriter.Null;
            if (error == null) error = TextWriter.Null;
            if (input == null) input = TextReader.Null;
            string configPath = String.IsNullOrEmpty(defaultSettingsPath)
                ? LightingSettings.DefaultPath : defaultSettingsPath;
            string command = (args[0] ?? String.Empty).ToLowerInvariant();
            try
            {
                switch (command)
                {
                    case "--help":
                    case "-h":
                    case "/?":
                        return PrintUsage(output, ExitOk);
                    case "--version":
                        output.WriteLine(BuildInfo.ProductName + " " + BuildInfo.Version);
                        return ExitOk;
                    case "--list":
                        return ListDevices(output, listPaths);
                    case "--status":
                        return ShowStatus(args, output, error, configPath);
                    case "--apply":
                        return Apply(args, output, error, deviceFactory, configPath);
                    case "--calibrate":
                        return Calibrate(args, output, error, input, deviceFactory, configPath);
                    default:
                        error.WriteLine("未知命令：" + args[0]);
                        return PrintUsage(error, ExitUsage);
                }
            }
            catch (UsageException ex)
            {
                error.WriteLine("参数错误：" + ex.Message);
                return ExitUsage;
            }
            catch (Exception ex)
            {
                error.WriteLine("错误：" + ex.Message);
                return ExitIo;
            }
        }

        private sealed class UsageException : Exception
        {
            public UsageException(string message) : base(message) { }
        }

        private static bool Need(string[] args, ref int i, out string value)
        {
            if (i + 1 >= args.Length) throw new UsageException(args[i] + " 后缺少值。");
            value = args[++i];
            return true;
        }

        private static int ParseChannel(string value)
        {
            int channel;
            if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out channel) ||
                channel < 1 || channel > LedChannel.All.Length)
                throw new UsageException("--channel 必须是 1 到 " + LedChannel.All.Length + "。");
            return channel - 1;
        }

        private static int PrintUsage(TextWriter writer, int code)
        {
            writer.WriteLine("MaxsunRgb " + BuildInfo.DisplayVersion + " · 铭瑄灯控命令行");
            writer.WriteLine();
            writer.WriteLine("用法：");
            writer.WriteLine("  MaxsunRgb.exe                                打开图形界面");
            writer.WriteLine("  MaxsunRgb.exe --tray                         启动到系统托盘");
            writer.WriteLine("  MaxsunRgb.exe --preview                      仅预览界面，不读写灯光和配置");
            writer.WriteLine("  MaxsunRgb-cli.exe --version                  显示版本");
            writer.WriteLine("  MaxsunRgb-cli.exe --list                     列出候选 USB 接口");
            writer.WriteLine("  MaxsunRgb-cli.exe --status [--settings 文件] 查看保存的配置");
            writer.WriteLine("  MaxsunRgb-cli.exe --apply [选项]             按当前配置或临时覆盖项输出");
            writer.WriteLine("  MaxsunRgb-cli.exe --calibrate --channel N [--observed RGB]");
            writer.WriteLine();
            writer.WriteLine("--apply 选项（亮度为 0–100%；不写 --save 就不会改配置文件）：");
            writer.WriteLine("  --channel N          只临时输出指定通道（1–4）；省略则使用已启用通道");
            writer.WriteLine("  --color RRGGBB       设置静态颜色，例如 FF8000");
            writer.WriteLine("  --effect NAME        static / breathing / rainbow / off");
            writer.WriteLine("  --brightness 0..100  软件亮度");
            writer.WriteLine("  --order XYZ          手动覆盖色序（RGB/RBG/GRB/GBR/BRG/BGR）");
            writer.WriteLine("  --save               写入成功后才持久化；手动色序标记为未实测");
            writer.WriteLine("  --settings 文件      使用指定配置文件");
            writer.WriteLine();
            writer.WriteLine("--calibrate：依次只点亮通道的原始字节 1、2、3，再按实际看到的");
            writer.WriteLine("红/绿/蓝填写。交互输入单个字母 R/G/B；也可用 --observed BRG 一次给出。");
            writer.WriteLine("程序不能自动看见灯带；校色结果来自你的观察，保存后自动恢复当前灯效。");
            return code;
        }

        private static int ListDevices(TextWriter output, Func<string[]> listPaths)
        {
            string[] paths = listPaths == null ? WinUsbDevice.FindCandidatePaths() : listPaths();
            if (paths == null || paths.Length == 0)
            {
                output.WriteLine("未发现候选接口（ENE 0x0CF2:0x7750）。");
                return ExitOk;
            }
            foreach (string path in paths) output.WriteLine(path);
            return ExitOk;
        }

        private static void LoadSettings(string path, out LightingSettings settings)
        {
            settings = LightingSettings.Load(path);
        }

        private static bool TryParseStrictEffect(string value, out LightingEffect effect)
        {
            string v = (value ?? String.Empty).Trim().ToLowerInvariant();
            if (v == "static" || v == "静态") { effect = LightingEffect.Static; return true; }
            if (v == "breathing" || v == "呼吸") { effect = LightingEffect.Breathing; return true; }
            if (v == "rainbow" || v == "flow" || v == "流光" || v == "彩虹") { effect = LightingEffect.Rainbow; return true; }
            if (v == "off" || v == "关灯" || v == "关闭") { effect = LightingEffect.Off; return true; }
            effect = LightingEffect.Static;
            return false;
        }

        private static bool TryParseColor(string value, out Color color)
        {
            color = Color.Black;
            string hex = (value ?? String.Empty).Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length != 6) return false;
            int rgb;
            if (!Int32.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) return false;
            color = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            return true;
        }

        private static int ShowStatus(string[] args, TextWriter output, TextWriter error, string configPath)
        {
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].Equals("--settings", StringComparison.OrdinalIgnoreCase)) Need(args, ref i, out configPath);
                else throw new UsageException("未知选项：" + args[i]);
            }
            LightingSettings s = LightingSettings.Load(configPath);
            output.WriteLine(BuildInfo.ProductTitle + " " + BuildInfo.DisplayVersion);
            output.WriteLine("配置文件：" + configPath + (File.Exists(configPath) ? "" : "（不存在，以下为默认值）"));
            output.WriteLine("颜色：#" + s.Color.R.ToString("X2") + s.Color.G.ToString("X2") + s.Color.B.ToString("X2") +
                " · 亮度 " + s.Brightness + "% · 模式 " + LightingSettings.EffectLabel(s.Effect));
            for (int i = 0; i < LedChannel.All.Length; i++)
            {
                LedChannel ch = LedChannel.Get(i);
                output.WriteLine("  " + (i + 1) + "  " + ch.Name.PadRight(9) +
                    (s.Selected[i] ? "启用" : "关闭") + "  色序 " + s.Orders[i] +
                    (s.Calibrated[i] ? "  已实测" : "  起始值/未实测"));
            }
            return ExitOk;
        }

        private static int Apply(string[] args, TextWriter output, TextWriter error,
            Func<ILedDevice> deviceFactory, string configPath)
        {
            int channel = -1;
            string colorText = null;
            string effectText = null;
            string orderText = null;
            string brightnessText = null;
            bool haveChannel = false, save = false;
            for (int i = 1; i < args.Length; i++)
            {
                string option = args[i].ToLowerInvariant();
                string value;
                if (option == "--save") { save = true; continue; }
                if (option == "--settings") { Need(args, ref i, out value); configPath = value; continue; }
                if (option == "--channel") { Need(args, ref i, out value); channel = ParseChannel(value); haveChannel = true; continue; }
                if (option == "--color") { Need(args, ref i, out colorText); continue; }
                if (option == "--effect") { Need(args, ref i, out effectText); continue; }
                if (option == "--order") { Need(args, ref i, out orderText); continue; }
                if (option == "--brightness") { Need(args, ref i, out brightnessText); continue; }
                throw new UsageException("未知选项：" + args[i]);
            }
            LightingSettings stored = LightingSettings.Load(configPath);
            LightingSettings planSettings = stored.Clone();
            LightingSettings saved = stored.Clone();
            if (colorText != null)
            {
                Color c;
                if (!TryParseColor(colorText, out c)) throw new UsageException("--color 需要 6 位十六进制 RGB，例如 FF8000。");
                planSettings.Color = c; saved.Color = c;
                planSettings.Effect = LightingEffect.Static; saved.Effect = LightingEffect.Static;
            }
            if (effectText != null)
            {
                LightingEffect e;
                if (!TryParseStrictEffect(effectText, out e)) throw new UsageException("未知灯效：" + effectText + "（可用 static/breathing/rainbow/off）。");
                planSettings.Effect = e; saved.Effect = e;
            }
            if (brightnessText != null)
            {
                int brightness;
                if (!Int32.TryParse(brightnessText, NumberStyles.Integer, CultureInfo.InvariantCulture, out brightness) ||
                    brightness < 0 || brightness > 100)
                    throw new UsageException("--brightness 必须是 0 到 100 的整数百分比。");
                planSettings.Brightness = brightness; saved.Brightness = brightness;
            }
            if (orderText != null)
            {
                string order = (orderText ?? String.Empty).Trim().ToUpperInvariant();
                if (!LedColorOrder.IsValid(order))
                    throw new UsageException("--order 必须是 RGB/RBG/GRB/GBR/BRG/BGR 之一。");
                for (int i = 0; i < planSettings.Orders.Length; i++)
                {
                    if (haveChannel && i != channel) continue;
                    if (!haveChannel && !planSettings.Selected[i]) continue;
                    planSettings.Orders[i] = order; saved.Orders[i] = order;
                    planSettings.Calibrated[i] = false; saved.Calibrated[i] = false;
                }
            }
            if (haveChannel)
            {
                for (int i = 0; i < planSettings.Selected.Length; i++) planSettings.Selected[i] = i == channel;
            }

            LightingPlan plan = planSettings.ToPlan(1);
            List<LedFrame> all = LightingRenderer.Build(plan, 0);
            List<LedFrame> send = new List<LedFrame>();
            for (int i = 0; i < all.Count; i++)
            {
                int index = all[i].Channel.Index;
                if (!haveChannel || index == channel) send.Add(all[i]);
            }

            using (ILedDevice ctl = deviceFactory())
            {
                ctl.Log = delegate(string message) { error.WriteLine(message); };
                string connectError;
                if (!ctl.Connect(out connectError))
                {
                    error.WriteLine("无法连接控制器：" + (connectError ?? "未知错误"));
                    return ExitConnect;
                }
                if (!ctl.WriteFrames(send))
                {
                    error.WriteLine("写入未完整确认，请检查控制器连接后重试。");
                    return ExitWrite;
                }
            }

            output.WriteLine("已应用：" + Describe(plan));
            if (save)
            {
                try
                {
                    saved.Save(configPath);
                    output.WriteLine("设置已保存：" + configPath);
                }
                catch (Exception ex)
                {
                    error.WriteLine("灯光已输出，但保存设置失败：" + ex.Message);
                    return ExitIo;
                }
            }
            return ExitOk;
        }

        private static string Describe(LightingPlan plan)
        {
            if (plan.Effect == LightingEffect.LaneProbe)
                return "校色探针 " + LedChannel.Get(plan.ProbeChannel).Name + " 物理字节 " + (plan.ProbeLane + 1);
            StringBuilder sb = new StringBuilder();
            sb.Append(LightingSettings.EffectLabel(plan.Effect));
            if (plan.Effect != LightingEffect.Off && plan.Effect != LightingEffect.Rainbow)
                sb.Append(" #").Append(plan.Color.R.ToString("X2")).Append(plan.Color.G.ToString("X2")).Append(plan.Color.B.ToString("X2"));
            sb.Append(" · 亮度 ").Append(plan.Brightness.ToString(CultureInfo.InvariantCulture)).Append("% · ");
            bool first = true;
            for (int i = 0; i < plan.Selected.Length; i++)
            {
                if (!plan.Selected[i]) continue;
                if (!first) sb.Append("，");
                first = false;
                sb.Append(LedChannel.Get(i).Name).Append("[").Append(plan.Orders[i]).Append("]");
            }
            if (first) sb.Append("全部输出已关闭");
            return sb.ToString();
        }

        private static char ObservedLane(string value)
        {
            if (String.IsNullOrEmpty(value)) return '?';
            string v = value.Trim().ToUpperInvariant();
            if (v.Length == 1)
            {
                if (v[0] == 'R' || v == "红" || v == "紅") return 'R';
                if (v[0] == 'G' || v == "绿" || v == "綠") return 'G';
                if (v[0] == 'B' || v == "蓝" || v == "藍") return 'B';
            }
            if (v.Length > 1)
            {
                // Also accept comma/space separated letters such as "B,R,G".
                StringBuilder compact = new StringBuilder();
                foreach (char c in v) if (c >= 'A' && c <= 'Z') compact.Append(c);
                if (compact.Length == 1) return ObservedLane(compact.ToString());
            }
            return '?';
        }

        private static bool TryReadObserved(string text, out string order)
        {
            order = null;
            if (String.IsNullOrEmpty(text)) return false;
            StringBuilder letters = new StringBuilder();
            foreach (char raw in text)
            {
                char c = raw;
                if (c == '红' || c == '紅') c = 'R';
                else if (c == '绿' || c == '綠') c = 'G';
                else if (c == '蓝' || c == '藍') c = 'B';
                else c = Char.ToUpperInvariant(c);
                if (c == 'R' || c == 'G' || c == 'B') letters.Append(c);
                else if (c == ',' || c == '，' || c == ' ' || c == '\t' || c == '-' || c == '/') continue;
                else return false;
            }
            if (letters.Length != 3) return false;
            bool r = false, g = false, b = false;
            for (int i = 0; i < 3; i++)
            {
                if (letters[i] == 'R' && !r) r = true;
                else if (letters[i] == 'G' && !g) g = true;
                else if (letters[i] == 'B' && !b) b = true;
                else return false;
            }
            order = letters.ToString();
            return true;
        }

        private static int Calibrate(string[] args, TextWriter output, TextWriter error, TextReader input,
            Func<ILedDevice> deviceFactory, string configPath)
        {
            int channel = -1;
            string observedText = null;
            for (int i = 1; i < args.Length; i++)
            {
                string option = args[i].ToLowerInvariant();
                string value;
                if (option == "--channel") { Need(args, ref i, out value); channel = ParseChannel(value); continue; }
                if (option == "--observed") { Need(args, ref i, out observedText); continue; }
                if (option == "--settings") { Need(args, ref i, out value); configPath = value; continue; }
                throw new UsageException("未知选项：" + args[i]);
            }
            if (channel < 0) throw new UsageException("--calibrate 需要 --channel 1..4。");
            string preObserved = null;
            if (observedText != null && !TryReadObserved(observedText, out preObserved))
                throw new UsageException("--observed 必须是三个不同的颜色字母，例如 RBG、B,R,G 或 蓝红绿。");
            LightingSettings original = LightingSettings.Load(configPath);
            LedChannel led = LedChannel.Get(channel);
            char[] seen = { '?', '?', '?' };
            long revision = 1;
            bool connected = false;
            bool saved = false;
            bool restoreAttempted = false;
            LightingSettings updated = null;
            using (ILedDevice ctl = deviceFactory())
            {
                ctl.Log = delegate(string message) { error.WriteLine(message); };
                try
                {
                    string connectError;
                    if (!ctl.Connect(out connectError))
                    {
                        error.WriteLine("无法连接控制器：" + (connectError ?? "未知错误"));
                        return ExitConnect;
                    }
                    connected = true;
                    output.WriteLine("逐路校色 · " + led.Name + " · 每次只驱动一路，其他输出显式置黑。");
                    output.WriteLine("程序不能看见灯带，请按实际发光填写；随时可按 Ctrl+C 取消。");
                    for (int lane = 0; lane < 3; lane++)
                    {
                        LightingPlan probe = original.ToPlan(revision++);
                        probe.Effect = LightingEffect.LaneProbe;
                        probe.ProbeChannel = channel;
                        probe.ProbeLane = lane;
                        if (!ctl.WriteFrames(LightingRenderer.Build(probe, 0)))
                        {
                            error.WriteLine("校色探针写入未完整确认；尚未保存任何更改。");
                            return ExitWrite;
                        }
                        if (preObserved != null)
                        {
                            seen[lane] = preObserved[lane];
                            output.WriteLine("物理字节 " + (lane + 1) + "/3 → 看到 " + seen[lane]);
                            continue;
                        }
                        int attempts = 0;
                        while (seen[lane] == '?')
                        {
                            if (attempts++ == 0)
                                output.WriteLine("物理字节 " + (lane + 1) + "/3 已点亮。");
                            output.Write("实际亮起的是？[R] 红 / [G] 绿 / [B] 蓝：");
                            output.Flush();
                            string line = input.ReadLine();
                            if (line == null)
                            {
                                error.WriteLine("输入已结束，校色取消，设置未改动。");
                                return ExitCancelled;
                            }
                            char answer = ObservedLane(line);
                            if (answer == '?')
                            {
                                error.WriteLine("请输入 R、G 或 B 中的一个字母。");
                                continue;
                            }
                            bool duplicate = false;
                            for (int j = 0; j < lane; j++) if (seen[j] == answer) duplicate = true;
                            if (duplicate)
                            {
                                error.WriteLine("这一颜色已在前面的物理字节观察到；三路应各不相同，请重新核对后输入。");
                                continue;
                            }
                            seen[lane] = answer;
                        }
                    }
                    string order = new string(seen);
                    updated = original.Clone();
                    updated.Orders[channel] = order;
                    updated.Calibrated[channel] = true;
                    try
                    {
                        updated.Save(configPath);
                        saved = true;
                    }
                    catch (Exception ex)
                    {
                        error.WriteLine("保存校色失败：" + ex.Message + "；设置未确认落盘，正在恢复原灯效。");
                        return ExitIo;
                    }
                    output.WriteLine("测得 " + led.Name + " 色序为 " + order + "：物理字节 " + order[0] + " → " +
                        order[1] + " → " + order[2] + "；已写入 " + configPath);
                    restoreAttempted = true;
                    return Restore(ctl, saved ? updated : original, ref revision, output, error);
                }
                finally
                {
                    if (connected && !restoreAttempted)
                    {
                        // Abort / probe failure / save failure must not leave a raw
                        // probe byte latched. The final normal write also clears
                        // every previously enabled output with its saved mapping.
                        LightingSettings restore = saved ? updated : original;
                        try
                        {
                            LightingPlan back = restore.ToPlan(revision++);
                            ctl.WriteFrames(LightingRenderer.Build(back, 0));
                        }
                        catch { }
                    }
                }
            }
        }

        private static int Restore(ILedDevice ctl, LightingSettings settings, ref long revision,
            TextWriter output, TextWriter error)
        {
            LightingPlan back = settings.ToPlan(revision++);
            if (!ctl.WriteFrames(LightingRenderer.Build(back, 0)))
            {
                error.WriteLine("校色结果已保存，但恢复当前灯效写入未完整确认；请重新连接或重新应用设置。");
                return ExitWrite;
            }
            output.WriteLine("已恢复当前灯效：" + Describe(back));
            return ExitOk;
        }
    }
}

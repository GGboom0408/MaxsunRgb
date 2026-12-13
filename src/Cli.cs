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
    static class Cli
    {
        public static int Run(string[] args)
        {
            var ctl = new LedController();
            ctl.Log = delegate(string s) { Console.WriteLine(s); };
            try
            {
                if (args[0] == "--list")
                {
                    foreach (var p in WinUsbDevice.FindCandidatePaths()) Console.WriteLine(p);
                    return 0;
                }
                if (!ctl.Connect()) return 2;

                if (args[0] == "--dump") { ctl.DumpRegisters(); return 0; }

                if (args[0] == "--color" || args[0] == "--off")
                {
                    int chIndex = 0, brightness = 100;
                    Color color = Color.Red;
                    for (int i = 1; i < args.Length; i++)
                    {
                        if (args[i] == "--channel" && i + 1 < args.Length) chIndex = int.Parse(args[++i]) - 1;
                        else if (args[i] == "--brightness" && i + 1 < args.Length) brightness = int.Parse(args[++i]);
                        else if (args[i] == "--color" && i + 1 < args.Length) color = ColorTranslator.FromHtml("#" + args[++i].TrimStart('#'));
                        else if (args[i] == "--order" && i + 1 < args.Length) LedController.ColorOrder = args[++i].ToUpperInvariant();
                    }
                    if (chIndex < 0 || chIndex >= LedChannel.All.Length) chIndex = 0;
                    var ch = LedChannel.All[chIndex];
                    if (args[0] == "--off")
                    {
                        ctl.TurnOff(ch); Console.WriteLine("已关闭 " + ch.Name);
                    }
                    else
                    {
                        bool ok = ctl.ApplySolid(ch, color, brightness);
                        Console.WriteLine((ok ? "已应用 " : "失败 ") + ch.Name + " " + color.Name + " 亮度=" + brightness);
                        if (!ok) return 3;
                    }
                    return 0;
                }

                if (args[0] == "--scan")
                {
                    foreach (var ch in LedChannel.All)
                    {
                        Console.WriteLine("点亮 " + ch.Name + " 3 秒 ...");
                        ctl.ApplySolid(ch, Color.Red, 220);
                        Thread.Sleep(3000);
                        ctl.TurnOff(ch);
                        Thread.Sleep(300);
                    }
                    return 0;
                }

                Console.WriteLine("用法:");
                Console.WriteLine("  MaxsunRgb.exe                     启动图形界面");
                Console.WriteLine("  MaxsunRgb.exe --list              列出设备接口路径");
                Console.WriteLine("  MaxsunRgb.exe --dump              打印寄存器");
                Console.WriteLine("  MaxsunRgb.exe --color FF0000 --channel 1 --brightness 200 [--order RBG]");
                Console.WriteLine("  MaxsunRgb.exe --off --channel 1");
                Console.WriteLine("  MaxsunRgb.exe --scan              逐个通道点亮 3 秒");
                return 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("错误: " + ex.Message);
                return 9;
            }
            finally { ctl.Dispose(); }
        }
    }
}

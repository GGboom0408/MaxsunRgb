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
    // 入口（支持 CLI）
    // ---------------------------------------------------------------------
    static class Program
    {
        static Mutex _instanceMutex;
        [STAThread]
        static void Main(string[] args)
        {
            bool startHidden = args.Length > 0 && (args[0] == "--tray" || args[0] == "--minimized");
            bool isCli = args.Length > 0 && !startHidden;
            if (!isCli)
            {
                bool createdNew;
                _instanceMutex = new Mutex(true, "MaxsunRgb_SingleInstance_GUI", out createdNew);
                if (!createdNew) return; // 已在托盘运行，避免第二实例争抢设备
            }
            if (startHidden)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(true));
                return;
            }
            if (args.Length > 0)
            {
                Environment.Exit(Cli.Run(args));
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(false));
        }
    }
}

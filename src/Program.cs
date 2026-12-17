using System;
using System.Threading;
using System.Windows.Forms;

namespace MaxsunRgb
{
    internal static class Program
    {
        private const string GuiMutexName = "MaxsunRgb_SingleInstance_GUI";

        [STAThread]
        private static int Main(string[] args)
        {
            string first = args.Length == 0 ? String.Empty : args[0].ToLowerInvariant();
            bool tray = first == "--tray" || first == "--minimized";
            bool preview = first == "--preview";
            if (args.Length > 0 && !tray && !preview) return Cli.Run(args);

            Application.EnableVisualStyles();
            // The manifest opts into system-DPI rendering. Graphics already use
            // high-quality ClearType; keep GDI text metrics consistent for that DPI.
            Application.SetCompatibleTextRenderingDefault(false);
            if (preview)
            {
                // Preview renders the real form but never opens the device, registers
                // autostart, creates a tray icon or saves settings.
                Application.Run(new MainForm(false, true, LightingSettings.DefaultPath));
                return 0;
            }

            bool createdNew;
            using (Mutex instance = new Mutex(true, GuiMutexName, out createdNew))
            {
                if (!createdNew) return 0;
                try
                {
                    Application.Run(new MainForm(tray, false, LightingSettings.DefaultPath));
                }
                finally
                {
                    try { instance.ReleaseMutex(); } catch { }
                }
            }
            return 0;
        }
    }
}

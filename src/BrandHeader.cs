using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MaxsunRgb
{
    /// <summary>Single source of the product version shown by the GUI and CLI.</summary>
    public static class BuildInfo
    {
        public const string Version = "1.1.0";
        public const string DisplayVersion = "v" + Version;
        public const string ProductName = "MaxsunRgb";
        public const string ProductTitle = "MaxsunRgb · 铭瑄灯控";
    }

    /// <summary>
    /// Original brand lockup drawn at runtime: a three-lane light ring and a
    /// typographic wordmark. No external images are needed by the executable.
    /// </summary>
    public sealed class BrandHeader : Control
    {
        public BrandHeader()
        {
            BackColor = Theme.Background;
            Font = Theme.Font(9f);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.StaticText;
            AccessibleName = "MaxsunRgb 铭瑄主板灯控 " + BuildInfo.DisplayVersion;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);

            float mark = Theme.S(42);
            RectangleF tile = new RectangleF(Theme.S(1), Theme.S(6), mark, mark);
            using (GraphicsPath tilePath = Theme.RoundPath(tile, Theme.S(13)))
            using (LinearGradientBrush tileFill = new LinearGradientBrush(
                       new PointF(tile.Left, tile.Top), new PointF(tile.Right, tile.Bottom),
                       Color.FromArgb(29, 49, 83), Color.FromArgb(38, 29, 78)))
            {
                g.FillPath(tileFill, tilePath);
            }
            Theme.StrokeRound(g, Color.FromArgb(148, 97, 162, 255), tile, Theme.S(13), Theme.S(1.2f));

            float cx = tile.X + tile.Width / 2f;
            float cy = tile.Y + tile.Height / 2f;
            float outer = Theme.S(16.2f);
            float ringWidth = Theme.S(3.1f);
            RectangleF ring = new RectangleF(cx - outer, cy - outer, outer * 2f, outer * 2f);
            DrawArc(g, ring, ringWidth, -82f, 96f, Color.FromArgb(255, 107, 134));
            DrawArc(g, ring, ringWidth, 32f, 96f, Color.FromArgb(73, 224, 168));
            DrawArc(g, ring, ringWidth, 146f, 96f, Color.FromArgb(82, 159, 255));

            using (SolidBrush glow = new SolidBrush(Color.FromArgb(58, 213, 246, 255)))
                g.FillEllipse(glow, cx - Theme.S(5.8f), cy - Theme.S(5.8f), Theme.S(11.6f), Theme.S(11.6f));
            using (SolidBrush core = new SolidBrush(Color.FromArgb(244, 250, 255)))
                g.FillEllipse(core, cx - Theme.S(3.2f), cy - Theme.S(3.2f), Theme.S(6.4f), Theme.S(6.4f));

            using (Font title = Theme.Latin(18f, FontStyle.Bold))
                Theme.DrawText(g, "MAXSUN RGB", title, Theme.TextPrimary,
                    Theme.S(58), Theme.S(0), Theme.S(235), Theme.S(29));
            using (Font sub = Theme.Font(8.5f, FontStyle.Regular))
                Theme.DrawText(g, "主板灯控  /  " + BuildInfo.DisplayVersion, sub, Theme.TextSecondary,
                    Theme.S(59), Theme.S(31), Theme.S(245), Theme.S(18));
        }

        private static void DrawArc(Graphics g, RectangleF rect, float width, float start, float sweep, Color color)
        {
            using (Pen halo = new Pen(Color.FromArgb(62, color), width * 2.05f))
            using (Pen pen = new Pen(color, width))
            {
                halo.StartCap = LineCap.Round;
                halo.EndCap = LineCap.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(halo, rect, start, sweep);
                g.DrawArc(pen, rect, start, sweep);
            }
        }
    }
}

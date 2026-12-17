using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MaxsunRgb
{
    /// <summary>Small original design system for the WinForms surface (no external UI framework).</summary>
    public static class Theme
    {
        public static readonly Color Background = Color.FromArgb(8, 13, 25);
        public static readonly Color BackgroundDeep = Color.FromArgb(5, 9, 19);
        public static readonly Color Surface = Color.FromArgb(17, 27, 47);
        public static readonly Color SurfaceRaised = Color.FromArgb(23, 36, 62);
        public static readonly Color SurfaceInset = Color.FromArgb(11, 19, 35);
        public static readonly Color Border = Color.FromArgb(39, 55, 83);
        public static readonly Color BorderSoft = Color.FromArgb(29, 43, 68);
        public static readonly Color TextPrimary = Color.FromArgb(243, 247, 255);
        public static readonly Color TextSecondary = Color.FromArgb(157, 175, 202);
        public static readonly Color TextMuted = Color.FromArgb(101, 122, 153);
        public static readonly Color Accent = Color.FromArgb(57, 215, 245);
        public static readonly Color AccentBlue = Color.FromArgb(82, 143, 255);
        public static readonly Color AccentViolet = Color.FromArgb(143, 119, 255);
        public static readonly Color AccentPink = Color.FromArgb(255, 107, 169);
        public static readonly Color Success = Color.FromArgb(73, 224, 168);
        public static readonly Color Warning = Color.FromArgb(255, 193, 101);
        public static readonly Color Danger = Color.FromArgb(255, 112, 132);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();
        private static readonly string UiFamilyName;
        private static readonly string LatinFamilyName;
        public static readonly float Scale;

        static Theme()
        {
            UiFamilyName = PickFamily("Microsoft YaHei UI", "Microsoft YaHei");
            LatinFamilyName = PickFamily("Segoe UI Semibold", "Segoe UI", UiFamilyName);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                Scale = g.DpiX / 96.0f;
            }
        }

        private static string PickFamily(params string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    using (FontFamily family = new FontFamily(name)) return family.Name;
                }
                catch { }
            }
            return SystemFonts.MessageBoxFont.FontFamily.Name;
        }

        public static int S(float logical)
        {
            return (int)Math.Round(logical * Scale, MidpointRounding.AwayFromZero);
        }

        public static Rectangle R(int x, int y, int w, int h)
        {
            return new Rectangle(S(x), S(y), S(w), S(h));
        }

        public static RectangleF RF(float x, float y, float w, float h)
        {
            return new RectangleF(x * Scale, y * Scale, w * Scale, h * Scale);
        }

        public static Font Font(float points, FontStyle style = FontStyle.Regular)
        {
            return GetFont(UiFamilyName, points, style);
        }

        public static Font Latin(float points, FontStyle style = FontStyle.Regular)
        {
            return GetFont(LatinFamilyName, points, style);
        }

        public static Font Mono(float points)
        {
            return GetFont("Consolas", points, FontStyle.Regular);
        }

        private static Font GetFont(string family, float points, FontStyle style)
        {
            string key = family + "|" + points.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            lock (FontCache)
            {
                Font font;
                if (!FontCache.TryGetValue(key, out font))
                {
                    try { font = new Font(family, points, style, GraphicsUnit.Point); }
                    catch { font = new Font(SystemFonts.MessageBoxFont.FontFamily, points, style, GraphicsUnit.Point); }
                    FontCache[key] = font;
                }
                return font;
            }
        }

        public static Color A(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color.R, color.G, color.B);
        }

        public static Color Mix(Color a, Color b, double amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }

        public static Color Lighten(Color color, double amount)
        {
            return Mix(color, Color.White, amount);
        }

        public static string Hex(Color color)
        {
            return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        public static GraphicsPath RoundPath(RectangleF rect, float radius)
        {
            float diameter = Math.Max(0.1f, Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height)));
            GraphicsPath path = new GraphicsPath();
            if (diameter <= 0.2f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float r = diameter / 2f;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, Color color, RectangleF rect, float radius)
        {
            using (GraphicsPath path = RoundPath(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void FillRoundLinear(Graphics g, RectangleF rect, float radius, Color first, Color second)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath path = RoundPath(rect, radius))
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, first, second, 18f))
                g.FillPath(brush, path);
        }

        public static void StrokeRound(Graphics g, Color color, RectangleF rect, float radius, float width)
        {
            using (GraphicsPath path = RoundPath(rect, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        public static void DrawGlow(Graphics g, RectangleF bounds, Color color, int alpha)
        {
            if (bounds.Width <= 1 || bounds.Height <= 1) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(bounds);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = A(color, alpha);
                    brush.SurroundColors = new[] { A(color, 0) };
                    brush.FocusScales = new PointF(0.12f, 0.12f);
                    g.FillPath(brush, path);
                }
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float width, float height,
            TextFormatFlags flags)
        {
            Rectangle bounds = new Rectangle((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(width), (int)Math.Round(height));
            TextRenderer.DrawText(g, text ?? String.Empty, font, bounds, color, flags | TextFormatFlags.NoPadding);
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y, float width, float height)
        {
            DrawText(g, text, font, color, x, y, width, height, TextFormatFlags.Left | TextFormatFlags.Top);
        }

        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }
    }
}

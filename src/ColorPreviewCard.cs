using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MaxsunRgb
{
    /// <summary>Editorial hero for the current light: large luminous swatch, values, mode and quick primaries.</summary>
    public sealed class ColorPreviewCard : Control
    {
        private static readonly Color[] Swatches =
        {
            Color.FromArgb(255, 0, 0),     // pure R — also an optical check colour
            Color.FromArgb(0, 255, 0),     // pure G
            Color.FromArgb(0, 0, 255),     // pure B
            Color.FromArgb(255, 177, 84),  // amber
            Color.FromArgb(61, 245, 195),  // mint
            Color.FromArgb(69, 215, 255),  // ice
            Color.FromArgb(111, 124, 255), // indigo
            Color.FromArgb(176, 124, 255), // violet
            Color.FromArgb(255, 107, 193), // pink
            Color.FromArgb(255, 232, 190), // warm white
            Color.FromArgb(245, 249, 255)  // neutral white
        };
        private static readonly string[] SwatchNames =
        {
            "纯红 R · 光学校验", "纯绿 G · 光学校验", "纯蓝 B · 光学校验",
            "琥珀", "薄荷", "冰蓝", "靛蓝", "星紫", "樱粉", "暖白", "柔白"
        };
        public const int CustomIndex = 11;

        private Color _color = Color.FromArgb(0x58, 0xD7, 0xFF);
        private LightingEffect _effect = LightingEffect.Static;
        private int _brightness = 100;
        private int _selectedCount = 2;
        private int _hover = -1;
        private readonly ToolTip _tip = new ToolTip();

        public event Action<Color> PresetSelected;
        public event EventHandler CustomRequested;

        public ColorPreviewCard()
        {
            BackColor = Theme.Background;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _tip.InitialDelay = 350;
            _tip.ReshowDelay = 120;
            AccessibleRole = AccessibleRole.Graphic;
            AccessibleName = "当前灯色预览与快捷色";
        }

        public void SetState(Color color, LightingEffect effect, int brightness, int selectedCount)
        {
            _color = color;
            _effect = effect;
            _brightness = FrameEncoder.ClampPercent(brightness);
            _selectedCount = selectedCount;
            Invalidate();
        }

        private static float DotX(int index)
        {
            return 253f + index * 31.6f;
        }

        private int HitSwatch(Point point)
        {
            for (int i = 0; i <= Swatches.Length; i++)
            {
                float dx = point.X - Theme.S(DotX(i));
                float dy = point.Y - Theme.S(177.5f);
                float radius = Theme.S(i == CustomIndex ? 13f : 14.5f);
                if (dx * dx + dy * dy <= radius * radius) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitSwatch(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                _tip.SetToolTip(this, hit == CustomIndex ? "调色盘 · 自定义任意颜色…" : (hit >= 0 ? SwatchNames[hit] : String.Empty));
                Invalidate();
            }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1) { _hover = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitSwatch(e.Location);
                if (hit == CustomIndex)
                {
                    EventHandler custom = CustomRequested;
                    if (custom != null) custom(this, EventArgs.Empty);
                }
                else if (hit >= 0)
                {
                    Action<Color> selected = PresetSelected;
                    if (selected != null) selected(Swatches[hit]);
                }
            }
            base.OnMouseClick(e);
        }

        private void DrawChip(Graphics g, string text, Color tone, ref float x, float y)
        {
            Font f = Theme.Font(8.25f, FontStyle.Bold);
            Size size = TextRenderer.MeasureText(g, text, f, new Size(Int32.MaxValue, Int32.MaxValue), TextFormatFlags.NoPadding);
            float w = size.Width + Theme.S(20);
            RectangleF chip = new RectangleF(x, y, w, Theme.S(25));
            Theme.FillRound(g, Theme.A(tone, 22), chip, Theme.S(8));
            Theme.StrokeRound(g, Theme.A(tone, 68), chip, Theme.S(8), 1f);
            TextRenderer.DrawText(g, text, f, Rectangle.Round(chip), tone,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            x += w + Theme.S(8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            RectangleF card = new RectangleF(0.8f, 0.8f, Width - 1.6f, Height - 1.6f);
            float cardRadius = Theme.S(19);
            Color tint = _effect == LightingEffect.Rainbow ? Color.FromArgb(137, 115, 255) : _color;
            double level = _effect == LightingEffect.Off ? 0.0 : _brightness / 100.0;
            Color top = Theme.Mix(Theme.SurfaceRaised, tint, 0.19);
            Color bottom = Theme.Mix(Theme.Surface, tint, 0.025);
            using (GraphicsPath path = Theme.RoundPath(card, cardRadius))
            {
                using (LinearGradientBrush brush = new LinearGradientBrush(card, top, bottom, 12f))
                    g.FillPath(brush, path);
                g.SetClip(path, CombineMode.Intersect);
                Theme.DrawGlow(g, Theme.RF(-35, 20, 270, 250), _effect == LightingEffect.Rainbow ? Theme.AccentViolet : _color,
                    _effect == LightingEffect.Off ? 24 : 70);
                Theme.DrawGlow(g, Theme.RF(Width / Theme.Scale - 250, -130, 380, 320), tint, _effect == LightingEffect.Off ? 16 : 42);
                // Inverted corner arcs: a quiet halo motif, clipped by the card silhouette.
                PointF halo = new PointF(Theme.S(598), Theme.S(-18));
                for (int i = 0; i < 3; i++)
                {
                    float r = Theme.S(76 + i * 30);
                    using (Pen ring = new Pen(Theme.A(tint, 22 - i * 5), 1f))
                        g.DrawEllipse(ring, halo.X - r, halo.Y - r, r * 2f, r * 2f);
                }
                g.ResetClip();
            }
            Theme.StrokeRound(g, Theme.A(tint, _effect == LightingEffect.Off ? 55 : 95), card, cardRadius, 1.15f);

            // Luminous orb.
            float cx = Theme.S(97), cy = Theme.S(102);
            if (_effect != LightingEffect.Off && _brightness > 0)
                Theme.DrawGlow(g, new RectangleF(cx - Theme.S(95), cy - Theme.S(95), Theme.S(190), Theme.S(190)), tint, (int)(_brightness * 1.10));
            float radius = Theme.S(44);
            RectangleF orb = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
            if (_effect == LightingEffect.Off || _brightness == 0)
            {
                Theme.FillRound(g, Color.FromArgb(20, 31, 51), orb, radius);
                Theme.StrokeRound(g, Theme.A(Theme.TextSecondary, 125), orb, radius, Theme.S(1.3f));
                using (Pen off = new Pen(Theme.A(Theme.TextSecondary, 190), Theme.S(2.2f)))
                {
                    off.StartCap = LineCap.Round;
                    off.EndCap = LineCap.Round;
                    g.DrawArc(off, cx - Theme.S(13), cy - Theme.S(12), Theme.S(26), Theme.S(26), -48, 276);
                    g.DrawLine(off, cx, cy - Theme.S(19), cx, cy - Theme.S(3));
                }
            }
            else
            {
                using (GraphicsPath orbPath = new GraphicsPath())
                {
                    orbPath.AddEllipse(orb);
                    GraphicsState state = g.Save();
                    g.SetClip(orbPath, CombineMode.Intersect);
                    if (_effect == LightingEffect.Rainbow)
                    {
                        using (LinearGradientBrush spectrum = new LinearGradientBrush(orb, Color.Red, Color.Red, 0f))
                        {
                            ColorBlend blend = new ColorBlend(7);
                            blend.Positions = new[] { 0f, 0.17f, 0.33f, 0.5f, 0.67f, 0.83f, 1f };
                            blend.Colors = new[] { Dim(Color.Red), Dim(Color.Yellow), Dim(Color.Lime), Dim(Color.Cyan), Dim(Color.Blue), Dim(Color.Magenta), Dim(Color.Red) };
                            spectrum.InterpolationColors = blend;
                            g.FillRectangle(spectrum, orb);
                        }
                        // Radial shading gives the spectrum a soft spherical read.
                        using (PathGradientBrush sheen = new PathGradientBrush(orbPath))
                        {
                            sheen.CenterColor = Color.FromArgb(110, 255, 255, 255);
                            sheen.SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) };
                            sheen.FocusScales = new PointF(0.05f, 0.05f);
                            g.FillPath(sheen, orbPath);
                        }
                    }
                    else
                    {
                        Color shown = Theme.Mix(Color.Black, _color, _brightness / 100.0);
                        using (PathGradientBrush light = new PathGradientBrush(orbPath))
                        {
                            light.CenterPoint = new PointF(cx - radius * 0.28f, cy - radius * 0.32f);
                            light.CenterColor = Theme.Lighten(shown, 0.45);
                            light.SurroundColors = new[] { Theme.Mix(shown, Color.Black, 0.22) };
                            light.FocusScales = new PointF(0.12f, 0.12f);
                            g.FillPath(light, orbPath);
                        }
                        using (SolidBrush speck = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                            g.FillEllipse(speck, orb.X + radius * 0.36f, orb.Y + radius * 0.25f, radius * 0.74f, radius * 0.52f);
                    }
                    g.Restore(state);
                }
                using (Pen rim = new Pen(Theme.A(Theme.Lighten(tint, 0.25), 160), Theme.S(1.3f)))
                    g.DrawEllipse(rim, orb);
                using (Pen outer = new Pen(Theme.A(tint, 53), Theme.S(1.2f)))
                    g.DrawEllipse(outer, cx - radius - Theme.S(9), cy - radius - Theme.S(9), (radius + Theme.S(9)) * 2f, (radius + Theme.S(9)) * 2f);
            }

            Color titleTint = Theme.TextPrimary;
            Theme.DrawText(g, "当前光源", Theme.Font(8.75f, FontStyle.Regular), Theme.TextSecondary,
                Theme.S(176), Theme.S(24), Theme.S(180), Theme.S(18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            // A little accent tick beside the eyebrow.
            Theme.FillRound(g, _effect == LightingEffect.Off ? Theme.TextMuted : tint, Theme.RF(164, 29, 3, 9), Theme.S(1.5f));
            Theme.DrawText(g, Theme.Hex(_color), Theme.Latin(25f, FontStyle.Bold), titleTint,
                Theme.S(173), Theme.S(42), Theme.S(360), Theme.S(42), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            string rgb = "R " + _color.R.ToString("000") + "    G " + _color.G.ToString("000") + "    B " + _color.B.ToString("000");
            Theme.DrawText(g, rgb, Theme.Font(9.25f, FontStyle.Regular), Theme.TextSecondary,
                Theme.S(176), Theme.S(87), Theme.S(370), Theme.S(19), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            float x = Theme.S(176), yy = Theme.S(116);
            Color modeTone = _effect == LightingEffect.Rainbow ? Color.FromArgb(185, 166, 255) :
                             (_effect == LightingEffect.Off ? Theme.TextSecondary : Theme.Accent);
            DrawChip(g, LightingSettings.EffectLabel(_effect), modeTone, ref x, yy);
            DrawChip(g, _selectedCount > 0 ? "亮度 " + _brightness + "%" : "未选择通道", _selectedCount > 0 ? Color.FromArgb(164, 190, 229) : Theme.Warning, ref x, yy);
            if (_selectedCount > 0) DrawChip(g, _selectedCount + " 路输出", Color.FromArgb(164, 190, 229), ref x, yy);

            Theme.DrawText(g, "快捷色", Theme.Font(8.25f, FontStyle.Regular), Theme.TextMuted,
                Theme.S(176), Theme.S(168), Theme.S(68), Theme.S(19), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            for (int i = 0; i <= Swatches.Length; i++)
            {
                float px = Theme.S(DotX(i)), py = Theme.S(177.5f);
                bool hover = _hover == i;
                float r = Theme.S(i == CustomIndex ? 11.2f : (hover ? 12f : 10.6f));
                if (i == CustomIndex)
                {
                    if (hover) Theme.DrawGlow(g, new RectangleF(px - r * 2.5f, py - r * 2.5f, r * 5f, r * 5f), Theme.Accent, 75);
                    using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(30, 51, 83) : Theme.SurfaceInset))
                        g.FillEllipse(b, px - r, py - r, r * 2f, r * 2f);
                    using (Pen border = new Pen(hover ? Theme.Accent : Theme.A(Theme.Accent, 130), Theme.S(1.2f)))
                        g.DrawEllipse(border, px - r, py - r, r * 2f, r * 2f);
                    using (Pen plus = new Pen(hover ? Theme.TextPrimary : Theme.Accent, Theme.S(1.7f)))
                    {
                        plus.StartCap = LineCap.Round; plus.EndCap = LineCap.Round;
                        g.DrawLine(plus, px - Theme.S(4.1f), py, px + Theme.S(4.1f), py);
                        g.DrawLine(plus, px, py - Theme.S(4.1f), px, py + Theme.S(4.1f));
                    }
                    continue;
                }
                Color c = Swatches[i];
                bool selected = _color.ToArgb() == c.ToArgb();
                if (hover) Theme.DrawGlow(g, new RectangleF(px - r * 2.9f, py - r * 2.9f, r * 5.8f, r * 5.8f), c, 120);
                using (SolidBrush b = new SolidBrush(c))
                    g.FillEllipse(b, px - r, py - r, r * 2f, r * 2f);
                using (Pen edge = new Pen(Color.FromArgb(i < 3 ? 115 : 75, 255, 255, 255), Theme.S(1f)))
                    g.DrawEllipse(edge, px - r, py - r, r * 2f, r * 2f);
                if (selected)
                {
                    float ringR = r + Theme.S(3.3f);
                    using (Pen ring = new Pen(Theme.TextPrimary, Theme.S(1.6f)))
                        g.DrawEllipse(ring, px - ringR, py - ringR, ringR * 2f, ringR * 2f);
                    using (Pen outer = new Pen(Theme.A(tint, 100), Theme.S(1f)))
                        g.DrawEllipse(outer, px - ringR - Theme.S(2.5f), py - ringR - Theme.S(2.5f), (ringR + Theme.S(2.5f)) * 2f, (ringR + Theme.S(2.5f)) * 2f);
                }
            }
        }

        private Color Dim(Color c)
        {
            return Theme.Mix(Color.Black, c, _brightness / 100.0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}

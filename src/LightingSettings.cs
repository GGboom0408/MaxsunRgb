using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace MaxsunRgb
{
    /// <summary>Versioned, per-channel settings with migration from v1's shared ColorOrder.</summary>
    public sealed class LightingSettings
    {
        public int Version = 2;
        public Color Color = Color.FromArgb(0x58, 0xD7, 0xFF);
        public int Brightness = 100;
        public LightingEffect Effect = LightingEffect.Static;
        public bool[] Selected = { true, true, false, false };
        public string[] Orders = { "RBG", "RBG", "RGB", "RGB" };
        public bool[] Calibrated = new bool[4];
        public bool ScanTutorialSeen;

        public static string DefaultOrderFor(int index)
        {
            // The addressable outputs start with the RBG value measured on the
            // user's ARGB strip. Analog 12V headers start from conventional RGB.
            // Both are editable starting points, not automatic detection.
            return index < 2 ? "RBG" : "RGB";
        }

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MaxsunRgb", "settings.ini"); }
        }

        public static LightingSettings CreateDefault()
        {
            LightingSettings s = new LightingSettings();
            for (int i = 0; i < s.Orders.Length; i++) s.Orders[i] = DefaultOrderFor(i);
            return s;
        }

        public LightingSettings Clone()
        {
            LightingSettings copy = (LightingSettings)MemberwiseClone();
            copy.Selected = (bool[])Selected.Clone();
            copy.Orders = (string[])Orders.Clone();
            copy.Calibrated = (bool[])Calibrated.Clone();
            return copy;
        }

        public LightingPlan ToPlan(long revision)
        {
            LightingPlan plan = new LightingPlan();
            plan.Effect = Effect;
            plan.Color = Color;
            plan.Brightness = FrameEncoder.ClampPercent(Brightness);
            plan.Selected = (bool[])Selected.Clone();
            plan.Orders = (string[])Orders.Clone();
            plan.Revision = revision;
            return plan;
        }

        public static LightingSettings Load(string path)
        {
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return CreateDefault();
            try
            {
                return Parse(File.ReadAllLines(path, Encoding.UTF8));
            }
            catch
            {
                return CreateDefault();
            }
        }

        public static LightingSettings Parse(string[] lines)
        {
            LightingSettings s = CreateDefault();
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (lines != null)
            {
                foreach (string raw in lines)
                {
                    string line = raw == null ? String.Empty : raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }

            string value;
            if (map.TryGetValue("Version", out value))
            {
                int v;
                if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) s.Version = v;
            }
            if (map.TryGetValue("Color", out value))
            {
                string hex = value.TrimStart('#');
                int rgb;
                if (hex.Length == 6 && Int32.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                    s.Color = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            }
            if (map.TryGetValue("Brightness", out value))
            {
                int b;
                if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                    s.Brightness = FrameEncoder.ClampPercent(b);
            }
            if (map.TryGetValue("Mode", out value))
                s.Effect = ParseEffect(value);

            // Channels first: a v1 ColorOrder applied to every port, but only the
            // ports the user had enabled were actually exercised. Migrate that
            // observation only to those channels; leave unused ports on defaults.
            if (map.TryGetValue("Channels", out value))
            {
                s.Selected = new bool[4];
                foreach (string piece in value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int idx;
                    if (Int32.TryParse(piece, NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) && idx >= 0 && idx < 4)
                        s.Selected[idx] = true;
                }
            }
            string legacy = null;
            if (map.TryGetValue("ColorOrder", out value)) legacy = value;
            for (int i = 0; i < 4; i++)
            {
                string key = "Order" + i.ToString(CultureInfo.InvariantCulture);
                string candidate = map.ContainsKey(key) ? map[key] : (s.Selected[i] ? legacy : null);
                if (candidate != null)
                {
                    string normalized = candidate.Trim().ToUpperInvariant();
                    if (LedColorOrder.IsValid(normalized)) s.Orders[i] = normalized;
                    else if (map.ContainsKey(key)) s.Orders[i] = DefaultOrderFor(i);
                }
                else s.Orders[i] = DefaultOrderFor(i);

                string calibratedKey = "Calibrated" + i.ToString(CultureInfo.InvariantCulture);
                bool calibrated;
                if (map.TryGetValue(calibratedKey, out value) &&
                    Boolean.TryParse(value, out calibrated))
                    s.Calibrated[i] = calibrated;
            }
            if (map.TryGetValue("ScanTutorialSeen", out value))
            {
                bool seen;
                if (Boolean.TryParse(value, out seen)) s.ScanTutorialSeen = seen;
            }
            return s;
        }

        public string Serialize()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# MaxsunRgb settings · one physical byte order per output");
            sb.AppendLine("Version=2");
            sb.AppendLine("Color=" + Color.R.ToString("X2") + Color.G.ToString("X2") + Color.B.ToString("X2"));
            sb.AppendLine("Brightness=" + FrameEncoder.ClampPercent(Brightness).ToString(CultureInfo.InvariantCulture));
            string mode;
            switch (Effect)
            {
                case LightingEffect.Breathing: mode = "呼吸"; break;
                case LightingEffect.Rainbow: mode = "彩虹"; break;
                case LightingEffect.Off: mode = "关闭"; break;
                default: mode = "静态"; break;
            }
            sb.AppendLine("Mode=" + mode);
            List<string> channels = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                if (Selected[i]) channels.Add(i.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Order" + i.ToString(CultureInfo.InvariantCulture) + "=" + LedColorOrder.Normalize(Orders[i], DefaultOrderFor(i)));
                sb.AppendLine("Calibrated" + i.ToString(CultureInfo.InvariantCulture) + "=" + (Calibrated[i] ? "true" : "false"));
            }
            sb.AppendLine("Channels=" + String.Join(",", channels.ToArray()));
            sb.AppendLine("ScanTutorialSeen=" + (ScanTutorialSeen ? "true" : "false"));
            return sb.ToString();
        }

        public void Save(string path)
        {
            if (String.IsNullOrEmpty(path)) path = DefaultPath;
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, Serialize(), new UTF8Encoding(false));
            if (!File.Exists(path))
            {
                File.Move(temporary, path);
                return;
            }
            try
            {
                // Prefer an atomic replace when the directory and file system support it.
                File.Replace(temporary, path, null);
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is PlatformNotSupportedException)) throw;
                // Some redirected or restricted profile directories reject ReplaceFile.
                // The complete file was already written to the sibling temporary path;
                // fall back to overwriting the destination in place and then clean up.
                File.Copy(temporary, path, true);
                File.Delete(temporary);
            }
        }

        public static LightingEffect ParseEffect(string value)
        {
            switch ((value ?? String.Empty).Trim())
            {
                case "呼吸": case "Breathing": case "breathing": return LightingEffect.Breathing;
                case "彩虹": case "流光": case "Rainbow": case "rainbow": return LightingEffect.Rainbow;
                case "关闭": case "关灯": case "Off": case "off": return LightingEffect.Off;
                default: return LightingEffect.Static;
            }
        }

        public static string EffectLabel(LightingEffect effect)
        {
            switch (effect)
            {
                case LightingEffect.Breathing: return "呼吸";
                case LightingEffect.Rainbow: return "流光";
                case LightingEffect.Off: return "关灯";
                default: return "静态";
            }
        }
    }
}

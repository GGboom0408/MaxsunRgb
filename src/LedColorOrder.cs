using System;

namespace MaxsunRgb
{
    /// <summary>
    /// A channel's physical byte order: position 0 in the string is the colour
    /// driven by the first byte of every three-byte LED slot.
    /// </summary>
    public static class LedColorOrder
    {
        public static readonly string[] All = { "RGB", "RBG", "GRB", "GBR", "BRG", "BGR" };

        public static bool IsValid(string value)
        {
            if (value == null || value.Length != 3) return false;
            bool r = false, g = false, b = false;
            for (int i = 0; i < 3; i++)
            {
                switch (value[i])
                {
                    case 'R': if (r) return false; r = true; break;
                    case 'G': if (g) return false; g = true; break;
                    case 'B': if (b) return false; b = true; break;
                    default: return false;
                }
            }
            return r && g && b;
        }

        public static string Normalize(string value, string fallback)
        {
            if (IsValid(value)) return value;
            string upper = (value ?? String.Empty).Trim().ToUpperInvariant();
            if (IsValid(upper)) return upper;
            if (IsValid(fallback)) return fallback;
            return "RGB";
        }

        public static string Require(string value)
        {
            if (IsValid(value)) return value;
            string upper = (value ?? String.Empty).Trim().ToUpperInvariant();
            if (!IsValid(upper))
                throw new ArgumentException("无效色序 \"" + (value ?? "") + "\"，应为 RGB、RBG、GRB、GBR、BRG、BGR 之一。");
            return upper;
        }

        /// <summary>Writes one logical R,G,B pixel into its physical slot order.</summary>
        public static void WritePixel(byte[] destination, int offset, byte r, byte g, byte b, string order)
        {
            if (destination == null) throw new ArgumentNullException("destination");
            if (offset < 0 || offset + 3 > destination.Length) throw new ArgumentOutOfRangeException("offset");
            if (!IsValid(order)) throw new ArgumentException("无效色序: " + order);
            for (int i = 0; i < 3; i++)
            {
                char c = order[i];
                destination[offset + i] = c == 'R' ? r : (c == 'G' ? g : b);
            }
        }

        public static byte[] MapPixel(byte r, byte g, byte b, string order)
        {
            byte[] result = new byte[3];
            WritePixel(result, 0, r, g, b, order);
            return result;
        }

        /// <summary>
        /// Inverse of WritePixel for diagnostics: recovers the logical colour
        /// from a physical slot triple.
        /// </summary>
        public static void ReadPixel(byte physical0, byte physical1, byte physical2, string order,
            out byte r, out byte g, out byte b)
        {
            if (!IsValid(order)) throw new ArgumentException("无效色序: " + order);
            byte[] p = { physical0, physical1, physical2 };
            r = g = b = 0;
            for (int i = 0; i < 3; i++)
            {
                if (order[i] == 'R') r = p[i];
                else if (order[i] == 'G') g = p[i];
                else b = p[i];
            }
        }
    }
}

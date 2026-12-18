using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TrayTemps
{
    public static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        // Crisp 5x7 pixel font for 16x16 stacked icons (ultra-sharp at 100% DPI and cleanly scalable)
        private static readonly Dictionary<char, string[]> Font5x7 = new Dictionary<char, string[]>
        {
            { '0', new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" } },
            { '1', new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" } },
            { '2', new[] { "01110", "10001", "00001", "00110", "01000", "10000", "11111" } },
            { '3', new[] { "01110", "10001", "00001", "00110", "00001", "10001", "01110" } },
            { '4', new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" } },
            { '5', new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" } },
            { '6', new[] { "00110", "01000", "10000", "11110", "10001", "10001", "01110" } },
            { '7', new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" } },
            { '8', new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" } },
            { '9', new[] { "01110", "10001", "10001", "01111", "00001", "00010", "01100" } },
            { '-', new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" } }
        };

        // Compact 4x7 font for 3-digit temps (e.g., 100C)
        private static readonly Dictionary<char, string[]> Font4x7 = new Dictionary<char, string[]>
        {
            { '0', new[] { "0110", "1001", "1001", "1001", "1001", "1001", "0110" } },
            { '1', new[] { "0100", "1100", "0100", "0100", "0100", "0100", "1110" } },
            { '2', new[] { "0110", "1001", "0001", "0010", "0100", "1000", "1111" } },
            { '3', new[] { "1110", "0001", "0001", "0110", "0001", "0001", "1110" } },
            { '4', new[] { "0010", "0110", "1010", "1111", "0010", "0010", "0010" } },
            { '5', new[] { "1111", "1000", "1110", "0001", "0001", "1001", "0110" } },
            { '6', new[] { "0110", "1000", "1110", "1001", "1001", "1001", "0110" } },
            { '7', new[] { "1111", "0001", "0010", "0100", "0100", "0100", "0100" } },
            { '8', new[] { "0110", "1001", "1001", "0110", "1001", "1001", "0110" } },
            { '9', new[] { "0110", "1001", "1001", "0111", "0001", "0010", "0100" } },
            { '-', new[] { "0000", "0000", "0000", "1111", "0000", "0000", "0000" } }
        };

        public static bool IsLightTaskbar()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val != null)
                            return Convert.ToInt32(val) == 1;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static Color GetTempColor(float? tempC, bool lightTaskbar)
        {
            if (!tempC.HasValue)
                return lightTaskbar ? Color.FromArgb(120, 130, 145) : Color.FromArgb(148, 163, 184);

            float t = tempC.Value;
            if (t >= 85f)
                return lightTaskbar ? Color.FromArgb(220, 38, 38) : Color.FromArgb(248, 113, 113);
            if (t >= 72f)
                return lightTaskbar ? Color.FromArgb(217, 119, 6) : Color.FromArgb(251, 191, 36);

            return lightTaskbar ? Color.FromArgb(24, 24, 27) : Color.FromArgb(241, 245, 249);
        }

        public static Icon CreateStackedIcon(float? cpuTempC, float? gpuTempC)
        {
            bool light = IsLightTaskbar();
            Size targetSize = SystemInformation.SmallIconSize;
            int w = Math.Max(16, targetSize.Width);
            int h = Math.Max(16, targetSize.Height);

            using (var base16 = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                Color cpuTextColor = GetTempColor(cpuTempC, light);
                Color gpuTextColor = GetTempColor(gpuTempC, light);
                Color cpuAccent = light ? Color.FromArgb(2, 132, 199) : Color.FromArgb(56, 189, 248);    // Subtle Sky Blue
                Color gpuAccent = light ? Color.FromArgb(5, 150, 105) : Color.FromArgb(52, 211, 153);   // Subtle Emerald

                DrawStackedRow16(base16, 0, cpuTempC, cpuTextColor, cpuAccent);
                DrawStackedRow16(base16, 9, gpuTempC, gpuTextColor, gpuAccent);

                if (w == 16 && h == 16)
                    return BitmapToManagedIcon(base16);

                using (var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(base16, new Rectangle(0, 0, w, h));
                    return BitmapToManagedIcon(scaled);
                }
            }
        }

        public static Icon CreateSingleSensorIcon(float? tempC, bool isGpu)
        {
            bool light = IsLightTaskbar();
            Size targetSize = SystemInformation.SmallIconSize;
            int w = Math.Max(16, targetSize.Width);
            int h = Math.Max(16, targetSize.Height);

            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

                string text = FormatTempDigits(tempC);
                Color textColor = GetTempColor(tempC, light);
                Color accent = isGpu
                    ? (light ? Color.FromArgb(5, 150, 105) : Color.FromArgb(52, 211, 153))
                    : (light ? Color.FromArgb(2, 132, 199) : Color.FromArgb(56, 189, 248));

                // Subtle 2px bottom accent bar identifying CPU (blue) vs GPU (green)
                int barH = Math.Max(2, h / 8);
                int barMargin = Math.Max(2, w / 8);
                using (var accentBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(accentBrush, barMargin, h - barH, w - (barMargin * 2), barH);
                }

                float fontSize = text.Length >= 3 ? h * 0.50f : h * 0.62f;
                using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var brush = new SolidBrush(textColor))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    var rect = new RectangleF(-1f, -1f, w + 2f, h - barH + 1f);
                    g.DrawString(text, font, brush, rect, sf);
                }

                return BitmapToManagedIcon(bmp);
            }
        }

        private static void DrawStackedRow16(Bitmap bmp, int yTop, float? tempC, Color textColor, Color accentColor)
        {
            string text = FormatTempDigits(tempC);

            if (text.Length >= 3)
            {
                // 3-digit (e.g. 100): 4px * 3 + 1px * 2 = 14px wide, centered at x=1
                int x = 1;
                foreach (char c in text)
                {
                    DrawGlyph(bmp, Font4x7, c, x, yTop, textColor);
                    x += 5;
                }
                return;
            }

            // 2-pixel wide subtle colored indicator pill on the left (x=0..1, y=yTop+1..yTop+5)
            for (int px = 0; px < 2; px++)
            {
                for (int py = yTop + 1; py <= yTop + 5; py++)
                {
                    bmp.SetPixel(px, py, accentColor);
                }
            }

            // 1 or 2 digits with crisp 5x7 font
            if (text.Length == 1)
            {
                DrawGlyph(bmp, Font5x7, text[0], 7, yTop, textColor);
            }
            else
            {
                DrawGlyph(bmp, Font5x7, text[0], 4, yTop, textColor);
                DrawGlyph(bmp, Font5x7, text[1], 10, yTop, textColor);
            }
        }

        private static void DrawGlyph(Bitmap bmp, Dictionary<char, string[]> font, char c, int x0, int y0, Color color)
        {
            string[] rows;
            if (!font.TryGetValue(c, out rows))
                rows = font['-'];

            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                int py = y0 + r;
                if (py < 0 || py >= bmp.Height) continue;

                for (int col = 0; col < row.Length; col++)
                {
                    if (row[col] == '1')
                    {
                        int px = x0 + col;
                        if (px >= 0 && px < bmp.Width)
                            bmp.SetPixel(px, py, color);
                    }
                }
            }
        }

        private static string FormatTempDigits(float? tempC)
        {
            if (!tempC.HasValue) return "--";
            int rounded = (int)Math.Round(tempC.Value);
            if (rounded < 0) rounded = 0;
            if (rounded > 199) rounded = 199;
            return rounded.ToString();
        }

        private static Icon BitmapToManagedIcon(Bitmap bmp)
        {
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using (Icon temp = Icon.FromHandle(hIcon))
                {
                    return (Icon)temp.Clone();
                }
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }
}

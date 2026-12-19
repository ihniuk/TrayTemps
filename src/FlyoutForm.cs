using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TrayTemps
{
    public sealed class FlyoutForm : Form
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        // Color Palette (Windows 11 sleek dark)
        private static readonly Color BgColor = Color.FromArgb(20, 23, 29);
        private static readonly Color CardColor = Color.FromArgb(29, 34, 43);
        private static readonly Color RowColor = Color.FromArgb(25, 29, 37);
        private static readonly Color BorderColor = Color.FromArgb(46, 54, 68);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
        private static readonly Color CpuAccent = Color.FromArgb(56, 189, 248);
        private static readonly Color GpuAccent = Color.FromArgb(52, 211, 153);
        private static readonly Color WarmAccent = Color.FromArgb(251, 191, 36);
        private static readonly Color HotAccent = Color.FromArgb(248, 113, 113);
        private static readonly Color BannerBg = Color.FromArgb(30, 41, 59);
        private static readonly Color ButtonBg = Color.FromArgb(38, 52, 74);
        private static readonly Color ButtonHoverBg = Color.FromArgb(51, 69, 98);

        private ThermalSnapshot _snapshot;
        private UpdateInfo _availableUpdate;
        private bool _isUpdating;
        private long _lastHiddenTick;

        private Rectangle _btnPawnIoRect = Rectangle.Empty;
        private Rectangle _btnAdminRect = Rectangle.Empty;
        private Rectangle _btnFanAutoRect = Rectangle.Empty;
        private Rectangle _btnFanHalfRect = Rectangle.Empty;
        private Rectangle _btnFanMaxRect = Rectangle.Empty;
        private Rectangle _btnUpdateRect = Rectangle.Empty;
        private bool _hoverPawnIo;
        private bool _hoverAdmin;
        private bool _hoverFanAuto;
        private bool _hoverFanHalf;
        private bool _hoverFanMax;
        private bool _hoverUpdate;

        public event Action RequestInstallPawnIo;
        public event Action RequestRestartAsAdmin;
        public event Action<FanMode> RequestSetFanMode;
        public event Action RequestApplyUpdate;

        public bool WasJustHidden
        {
            get { return (Environment.TickCount - _lastHiddenTick) < 250; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public FlyoutForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = BgColor;
            Width = 332;
            Height = 360;
            KeyPreview = true;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch
            {
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            _lastHiddenTick = Environment.TickCount;
            Hide();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                _lastHiddenTick = Environment.TickCount;
                Hide();
            }
        }

        public void UpdateSnapshot(ThermalSnapshot snapshot)
        {
            _snapshot = snapshot;
            RefreshLayoutHeight();
            Invalidate();
        }

        public void SetAvailableUpdate(UpdateInfo update)
        {
            _availableUpdate = update;
            _isUpdating = false;
            RefreshLayoutHeight();
            Invalidate();
        }

        public void SetUpdatingState(bool updating)
        {
            _isUpdating = updating;
            Invalidate();
        }

        private void RefreshLayoutHeight()
        {
            if (_snapshot == null) return;
            int newHeight = CalculateDesiredHeight(_snapshot);
            if (Height != newHeight)
            {
                Height = newHeight;
                if (Visible)
                    PositionNearTray();
            }
        }

        public void ShowNearTray()
        {
            if (_snapshot != null)
                Height = CalculateDesiredHeight(_snapshot);

            PositionNearTray();
            Show();
            Activate();
            BringToFront();
        }

        private void PositionNearTray()
        {
            Screen screen = Screen.FromPoint(Cursor.Position);
            Rectangle work = screen.WorkingArea;
            const int margin = 10;

            int x = work.Right - Width - margin;
            int y = work.Bottom - Height - margin;

            // Keep on-screen in all taskbar orientations
            if (x < work.Left + margin) x = work.Left + margin;
            if (y < work.Top + margin) y = work.Top + margin;

            Location = new Point(x, y);
        }

        private int CalculateDesiredHeight(ThermalSnapshot s)
        {
            if (s == null) return 220;

            int h = 14; // top padding
            h += 24;    // header
            h += 10;
            h += 82;    // primary CPU + GPU cards

            // Optional CPU CCD/Die details line (AMD Ryzen)
            if (s.CpuDetails != null && s.CpuDetails.Count > 0)
                h += 26;

            // Optional GPU extra sensors line (Hot Spot / VRAM)
            var primaryGpu = s.Gpus.FirstOrDefault(g => g.HotSpotTempC.HasValue || g.MemoryTempC.HasValue);
            if (primaryGpu != null)
                h += 26;

            // CPU Cores grid
            if (s.Cores.Count > 0)
            {
                int rows = (s.Cores.Count + 1) / 2;
                h += 14 + 18 + (rows * 24) + ((rows - 1) * 4);
            }

            // Drives
            h += 14 + 18;
            int driveCount = Math.Max(1, s.Drives.Count);
            h += (driveCount * 26) + ((driveCount - 1) * 4);

            // RAM
            h += 14 + 18;
            int ramRows = s.RamTemps.Count > 0 ? (s.RamTemps.Count + 1) : 1;
            h += (ramRows * 26) + ((ramRows - 1) * 4);

            // Cooling / Fan Control section (ThinkPad EC + Desktop Motherboard/GPU fans)
            if (s.Fan != null)
                h += 14 + 18 + 30;

            // Elevation / PawnIO banner if needed
            if (!s.IsPawnIoInstalled || !s.IsAdmin)
                h += 14 + 54;

            // Update available banner if pending
            if (_availableUpdate != null)
                h += 10 + 32;

            h += 14; // bottom padding
            return h;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool p = !_btnPawnIoRect.IsEmpty && _btnPawnIoRect.Contains(e.Location);
            bool a = !_btnAdminRect.IsEmpty && _btnAdminRect.Contains(e.Location);
            bool fa = !_btnFanAutoRect.IsEmpty && _btnFanAutoRect.Contains(e.Location);
            bool fh = !_btnFanHalfRect.IsEmpty && _btnFanHalfRect.Contains(e.Location);
            bool fm = !_btnFanMaxRect.IsEmpty && _btnFanMaxRect.Contains(e.Location);
            bool u = !_btnUpdateRect.IsEmpty && _btnUpdateRect.Contains(e.Location);
            if (p != _hoverPawnIo || a != _hoverAdmin || fa != _hoverFanAuto || fh != _hoverFanHalf || fm != _hoverFanMax || u != _hoverUpdate)
            {
                _hoverPawnIo = p;
                _hoverAdmin = a;
                _hoverFanAuto = fa;
                _hoverFanHalf = fh;
                _hoverFanMax = fm;
                _hoverUpdate = u;
                Cursor = (p || a || fa || fh || fm || u) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverPawnIo || _hoverAdmin || _hoverFanAuto || _hoverFanHalf || _hoverFanMax || _hoverUpdate)
            {
                _hoverPawnIo = false;
                _hoverAdmin = false;
                _hoverFanAuto = false;
                _hoverFanHalf = false;
                _hoverFanMax = false;
                _hoverUpdate = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;

            if (!_btnFanAutoRect.IsEmpty && _btnFanAutoRect.Contains(e.Location))
            {
                var handler = RequestSetFanMode;
                if (handler != null) handler(FanMode.Auto);
            }
            else if (!_btnFanHalfRect.IsEmpty && _btnFanHalfRect.Contains(e.Location))
            {
                var handler = RequestSetFanMode;
                if (handler != null) handler(FanMode.Half);
            }
            else if (!_btnFanMaxRect.IsEmpty && _btnFanMaxRect.Contains(e.Location))
            {
                var handler = RequestSetFanMode;
                if (handler != null) handler(FanMode.Max);
            }
            else if (!_btnUpdateRect.IsEmpty && _btnUpdateRect.Contains(e.Location))
            {
                if (!_isUpdating)
                {
                    var handler = RequestApplyUpdate;
                    if (handler != null) handler();
                }
            }
            else if (!_btnPawnIoRect.IsEmpty && _btnPawnIoRect.Contains(e.Location))
            {
                Hide();
                var handler = RequestInstallPawnIo;
                if (handler != null) handler();
            }
            else if (!_btnAdminRect.IsEmpty && _btnAdminRect.Contains(e.Location))
            {
                Hide();
                var handler = RequestRestartAsAdmin;
                if (handler != null) handler();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Subtle outer frame border
            using (var borderPen = new Pen(BorderColor, 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }

            _btnPawnIoRect = Rectangle.Empty;
            _btnAdminRect = Rectangle.Empty;
            _btnFanAutoRect = Rectangle.Empty;
            _btnFanHalfRect = Rectangle.Empty;
            _btnFanMaxRect = Rectangle.Empty;
            _btnUpdateRect = Rectangle.Empty;

            ThermalSnapshot s = _snapshot;
            const int pad = 14;
            int contentW = Width - (pad * 2);
            int y = pad;

            using (var fontTitle = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var fontSection = new Font("Segoe UI", 7.8f, FontStyle.Bold))
            using (var fontBigTemp = new Font("Segoe UI", 19f, FontStyle.Bold))
            using (var fontLabel = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var fontValue = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (var fontSmall = new Font("Segoe UI", 7.5f, FontStyle.Regular))
            {
                // Header
                DrawText(g, "SYSTEM THERMALS", fontTitle, TextSecondary, pad, y);
                string rightHeader = s != null ? s.Timestamp.ToString("HH:mm:ss") : "Loading...";
                DrawTextRight(g, rightHeader, fontSmall, TextMuted, pad + contentW, y + 1);
                y += 24;

                if (s == null)
                {
                    DrawText(g, "Reading hardware sensors...", fontLabel, TextSecondary, pad, y + 12);
                    return;
                }

                // Top summary cards: CPU & GPU
                y += 6;
                int gap = 10;
                int cardW = (contentW - gap) / 2;
                int cardH = 82;

                string cpuSub = ShortenCpuName(s.CpuName);
                string cpuMeta = s.CpuLoadPct.HasValue
                    ? string.Format("{0:0}% load{1}", s.CpuLoadPct.Value, s.CpuTempIsAcpiFallback ? " · ACPI" : "")
                    : (s.CpuTempIsAcpiFallback ? "Thermal Zone" : "");

                DrawPrimaryCard(g, new Rectangle(pad, y, cardW, cardH),
                    "CPU", s.CpuTempC, cpuSub, cpuMeta, CpuAccent, s.CpuTempHistory,
                    fontSection, fontBigTemp, fontSmall);

                string gpuSub = ShortenGpuName(s.PrimaryGpuName);
                string gpuMeta = s.PrimaryGpuLoadPct.HasValue
                    ? string.Format("{0:0}% load", s.PrimaryGpuLoadPct.Value)
                    : (s.PrimaryGpuTempC.HasValue ? "Active" : "No sensor");

                DrawPrimaryCard(g, new Rectangle(pad + cardW + gap, y, cardW, cardH),
                    "GPU", s.PrimaryGpuTempC, gpuSub, gpuMeta, GpuAccent, s.GpuTempHistory,
                    fontSection, fontBigTemp, fontSmall);

                y += cardH;

                // Optional CPU CCD/Die details (AMD Ryzen)
                if (s.CpuDetails != null && s.CpuDetails.Count > 0)
                {
                    y += 6;
                    var ccdParts = s.CpuDetails.Select(d => string.Format("{0} {1:0}°C", d.Label, d.TempC)).ToList();
                    Rectangle ccdStrip = new Rectangle(pad, y, contentW, 20);
                    FillRoundedRect(g, ccdStrip, 5, RowColor);
                    DrawText(g, "CPU Dies", fontSmall, TextMuted, ccdStrip.X + 8, ccdStrip.Y + 3);
                    DrawTextRight(g, string.Join("   ·   ", ccdParts), fontSmall, TextSecondary, ccdStrip.Right - 8, ccdStrip.Y + 3);
                    y += 20;
                }

                // Optional GPU secondary thermal details (Hot Spot / Memory Junction)
                var detailedGpu = s.Gpus.FirstOrDefault(gpu => gpu.HotSpotTempC.HasValue || gpu.MemoryTempC.HasValue);
                if (detailedGpu != null)
                {
                    y += 6;
                    var parts = new List<string>();
                    if (detailedGpu.HotSpotTempC.HasValue)
                        parts.Add(string.Format("Hot Spot {0:0}°C", detailedGpu.HotSpotTempC.Value));
                    if (detailedGpu.MemoryTempC.HasValue)
                        parts.Add(string.Format("VRAM {0:0}°C", detailedGpu.MemoryTempC.Value));

                    Rectangle strip = new Rectangle(pad, y, contentW, 20);
                    FillRoundedRect(g, strip, 5, RowColor);
                    DrawText(g, "GPU Details", fontSmall, TextMuted, strip.X + 8, strip.Y + 3);
                    DrawTextRight(g, string.Join("   ·   ", parts), fontSmall, TextSecondary, strip.Right - 8, strip.Y + 3);
                    y += 20;
                }

                // CPU Cores section
                if (s.Cores.Count > 0)
                {
                    y += 14;
                    DrawText(g, "CPU CORES", fontSection, TextMuted, pad, y);
                    if (s.Cores.All(c => !c.TempC.HasValue))
                    {
                        string coreNote = (!s.IsPawnIoInstalled || !s.IsAdmin) ? "Needs PawnIO + Admin" : "Core loads";
                        DrawTextRight(g, coreNote, fontSmall, TextMuted, pad + contentW, y);
                    }
                    y += 18;

                    int colGap = 6;
                    int colW = (contentW - colGap) / 2;
                    for (int i = 0; i < s.Cores.Count; i++)
                    {
                        int col = i % 2;
                        int row = i / 2;
                        int rx = pad + (col * (colW + colGap));
                        int ry = y + (row * 28);

                        var core = s.Cores[i];
                        Rectangle cell = new Rectangle(rx, ry, colW, 24);
                        FillRoundedRect(g, cell, 5, RowColor);

                        Color dotColor = core.TempC.HasValue ? GetThermalColor(core.TempC.Value, CpuAccent) : TextMuted;
                        using (var dotBrush = new SolidBrush(dotColor))
                            g.FillEllipse(dotBrush, cell.X + 8, cell.Y + 9, 6, 6);

                        DrawText(g, core.Label, fontLabel, TextSecondary, cell.X + 20, cell.Y + 4);

                        if (core.TempC.HasValue)
                        {
                            string tStr = string.Format("{0:0}°C", core.TempC.Value);
                            DrawTextRight(g, tStr, fontValue, GetThermalTextColor(core.TempC.Value), cell.Right - 8, cell.Y + 4);
                        }
                        else
                        {
                            string lStr = core.LoadPct.HasValue ? string.Format("{0:0}%", core.LoadPct.Value) : "—";
                            DrawTextRight(g, lStr, fontSmall, TextMuted, cell.Right - 8, cell.Y + 5);
                        }
                    }

                    int coreRows = (s.Cores.Count + 1) / 2;
                    y += (coreRows * 24) + ((coreRows - 1) * 4);
                }

                // Drives section
                y += 14;
                DrawText(g, "DRIVES", fontSection, TextMuted, pad, y);
                y += 18;

                if (s.Drives.Count == 0)
                {
                    DrawSensorRow(g, new Rectangle(pad, y, contentW, 26), "No drives detected", null, null, fontLabel, fontValue, fontSmall);
                    y += 26;
                }
                else
                {
                    for (int i = 0; i < s.Drives.Count; i++)
                    {
                        var d = s.Drives[i];
                        string fallbackNote = d.TempC.HasValue ? null : (s.IsAdmin ? "No sensor" : "Admin needed");
                        DrawSensorRow(g, new Rectangle(pad, y, contentW, 26),
                            TrimToWidth(g, d.Name, fontLabel, contentW - 95),
                            d.TempC, fallbackNote, fontLabel, fontValue, fontSmall);
                        y += (i < s.Drives.Count - 1) ? 30 : 26;
                    }
                }

                // Memory (RAM) section
                y += 14;
                DrawText(g, "MEMORY (RAM)", fontSection, TextMuted, pad, y);
                y += 18;

                if (s.RamTemps.Count > 0)
                {
                    for (int i = 0; i < s.RamTemps.Count; i++)
                    {
                        var r = s.RamTemps[i];
                        DrawSensorRow(g, new Rectangle(pad, y, contentW, 26),
                            TrimToWidth(g, r.Name, fontLabel, contentW - 70),
                            r.TempC, null, fontLabel, fontValue, fontSmall);
                        y += 30;
                    }
                }

                string ramSummary = s.RamTotalGb > 0
                    ? string.Format("{0:0.0} / {1:0.0} GB ({2:0}%)", s.RamUsedGb, s.RamTotalGb, s.RamLoadPct)
                    : "System Memory";
                string ramRight = s.RamTemps.Count > 0
                    ? "Usage"
                    : ((s.IsAdmin && s.IsPawnIoInstalled) ? "No DIMM sensor" : "Needs PawnIO/Admin");

                DrawSensorRow(g, new Rectangle(pad, y, contentW, 26), ramSummary, null, ramRight, fontLabel, fontValue, fontSmall);
                y += 26;

                // Unified Cooling / Fan Control section (Auto / 50% / Max)
                if (s.Fan != null)
                {
                    y += 14;
                    DrawText(g, "COOLING", fontSection, TextMuted, pad, y);

                    string rpmRight;
                    if (s.Fan.Fans != null && s.Fan.Fans.Count > 0)
                    {
                        var shown = s.Fan.Fans.Take(3).Select(f => f.Rpm.ToString()).ToArray();
                        rpmRight = string.Join(" · ", shown) + " RPM";
                    }
                    else if (s.Fan.IsControlAvailable)
                    {
                        rpmRight = s.Fan.Mode == FanMode.Auto ? "BIOS Auto" : (s.Fan.Mode == FanMode.Half ? "50% Active" : "Max Active");
                    }
                    else
                    {
                        rpmRight = (!s.IsPawnIoInstalled || !s.IsAdmin) ? "Needs PawnIO + Admin" : "No fan sensors";
                    }
                    DrawTextRight(g, TrimToWidth(g, rpmRight, fontSmall, contentW - 75), fontSmall, TextSecondary, pad + contentW, y);
                    y += 18;

                    Rectangle segBg = new Rectangle(pad, y, contentW, 30);
                    FillRoundedRect(g, segBg, 6, RowColor);
                    using (var pen = new Pen(BorderColor, 1f))
                        DrawRoundedRect(g, segBg, 6, pen);

                    int innerPad = 3;
                    int segGap = 4;
                    int segW = (contentW - (innerPad * 2) - (segGap * 2)) / 3;
                    int segH = segBg.Height - (innerPad * 2);
                    int segY = segBg.Y + innerPad;

                    _btnFanAutoRect = new Rectangle(segBg.X + innerPad, segY, segW, segH);
                    _btnFanHalfRect = new Rectangle(_btnFanAutoRect.Right + segGap, segY, segW, segH);
                    _btnFanMaxRect = new Rectangle(_btnFanHalfRect.Right + segGap, segY, segBg.Right - innerPad - (_btnFanHalfRect.Right + segGap), segH);

                    DrawFanSegment(g, _btnFanAutoRect, "Auto", s.Fan.Mode == FanMode.Auto, _hoverFanAuto,
                        Color.FromArgb(24, 58, 52), GpuAccent, fontSmall);
                    DrawFanSegment(g, _btnFanHalfRect, "50%", s.Fan.Mode == FanMode.Half, _hoverFanHalf,
                        Color.FromArgb(3, 105, 161), Color.White, fontSmall);
                    DrawFanSegment(g, _btnFanMaxRect, "Max", s.Fan.Mode == FanMode.Max, _hoverFanMax,
                        Color.FromArgb(2, 132, 199), Color.White, fontSmall);

                    y += 30;
                }

                // Discreet sensor-unlock banner when PawnIO or Admin isn't active yet
                if (!s.IsPawnIoInstalled || !s.IsAdmin)
                {
                    y += 14;
                    Rectangle banner = new Rectangle(pad, y, contentW, 54);
                    FillRoundedRect(g, banner, 7, BannerBg);
                    using (var pen = new Pen(BorderColor, 1f))
                        DrawRoundedRect(g, banner, 7, pen);

                    string bannerTitle = "Unlock CPU, core, RAM & fan control:";
                    DrawText(g, bannerTitle, fontSmall, TextSecondary, banner.X + 10, banner.Y + 7);

                    int bx = banner.X + 10;
                    int by = banner.Y + 25;
                    int bh = 22;

                    if (!s.IsPawnIoInstalled)
                    {
                        _btnPawnIoRect = new Rectangle(bx, by, 118, bh);
                        FillRoundedRect(g, _btnPawnIoRect, 5, _hoverPawnIo ? ButtonHoverBg : ButtonBg);
                        DrawCenteredText(g, "Install PawnIO", fontSmall, CpuAccent, _btnPawnIoRect);
                        bx += 126;
                    }

                    if (!s.IsAdmin)
                    {
                        _btnAdminRect = new Rectangle(bx, by, 114, bh);
                        FillRoundedRect(g, _btnAdminRect, 5, _hoverAdmin ? ButtonHoverBg : ButtonBg);
                        DrawCenteredText(g, "Run as Admin", fontSmall, GpuAccent, _btnAdminRect);
                    }
                    y += 54;
                }

                // Discreet update banner when a newer GitHub release is available
                if (_availableUpdate != null)
                {
                    y += 10;
                    Rectangle uRow = new Rectangle(pad, y, contentW, 32);
                    FillRoundedRect(g, uRow, 6, BannerBg);
                    using (var pen = new Pen(BorderColor, 1f))
                        DrawRoundedRect(g, uRow, 6, pen);

                    DrawText(g, _isUpdating ? "Downloading MSI..." : ("Update ready: " + _availableUpdate.TagName), fontSmall, TextSecondary, uRow.X + 10, uRow.Y + 9);
                    _btnUpdateRect = new Rectangle(uRow.Right - 96, uRow.Y + 4, 90, 24);
                    FillRoundedRect(g, _btnUpdateRect, 5, _isUpdating ? ButtonBg : (_hoverUpdate ? Color.FromArgb(14, 165, 233) : Color.FromArgb(2, 132, 199)));
                    DrawCenteredText(g, _isUpdating ? "Updating..." : "Update Now", fontSmall, _isUpdating ? TextMuted : Color.White, _btnUpdateRect);
                }
            }
        }

        private void DrawPrimaryCard(
            Graphics g,
            Rectangle rect,
            string label,
            float? tempC,
            string subName,
            string metaText,
            Color baseAccent,
            List<float> history,
            Font fontSection,
            Font fontBigTemp,
            Font fontSmall)
        {
            Color accent = tempC.HasValue ? GetThermalColor(tempC.Value, baseAccent) : TextMuted;

            FillRoundedRect(g, rect, 8, CardColor);

            // Subtle background area sparkline clipped inside the rounded card
            if (history != null && history.Count >= 2)
            {
                DrawCardSparkline(g, rect, history, accent);
            }

            using (var pen = new Pen(BorderColor, 1f))
                DrawRoundedRect(g, rect, 8, pen);

            // Top label + subtle colored pill
            using (var brush = new SolidBrush(accent))
                g.FillEllipse(brush, rect.X + 10, rect.Y + 12, 6, 6);
            DrawText(g, label, fontSection, TextSecondary, rect.X + 20, rect.Y + 8);
            if (!string.IsNullOrEmpty(metaText))
                DrawTextRight(g, metaText, fontSmall, TextMuted, rect.Right - 10, rect.Y + 9);

            // Big temperature readout
            string tempStr = tempC.HasValue ? string.Format("{0:0}°C", tempC.Value) : "—";
            DrawText(g, tempStr, fontBigTemp, tempC.HasValue ? GetThermalTextColor(tempC.Value) : TextMuted, rect.X + 9, rect.Y + 24);

            // Model name
            if (!string.IsNullOrEmpty(subName))
                DrawText(g, TrimToWidth(g, subName, fontSmall, rect.Width - 20), fontSmall, TextMuted, rect.X + 10, rect.Y + 58);

            // Bottom thermal bar (30C -> 100C scale)
            Rectangle barBg = new Rectangle(rect.X + 10, rect.Bottom - 8, rect.Width - 20, 3);
            FillRoundedRect(g, barBg, 2, Color.FromArgb(40, 48, 62));
            if (tempC.HasValue)
            {
                float ratio = Math.Max(0.08f, Math.Min(1f, (tempC.Value - 25f) / 75f));
                int fillW = Math.Max(4, (int)(barBg.Width * ratio));
                FillRoundedRect(g, new Rectangle(barBg.X, barBg.Y, fillW, barBg.Height), 2, accent);
            }
        }

        private static void DrawCardSparkline(Graphics g, Rectangle cardRect, List<float> history, Color accent)
        {
            int count = history.Count;
            if (count < 2) return;

            // Keep sparkline tucked cleanly in the background behind the readout
            float left = cardRect.X + 1f;
            float right = cardRect.Right - 1f;
            float top = cardRect.Y + 26f;
            float bottom = cardRect.Bottom - 10f;
            float graphW = right - left;
            float graphH = bottom - top;
            if (graphW <= 4f || graphH <= 4f) return;

            float minVal = history[0];
            float maxVal = history[0];
            for (int i = 1; i < count; i++)
            {
                if (history[i] < minVal) minVal = history[i];
                if (history[i] > maxVal) maxVal = history[i];
            }

            // Dynamic range with comfortable padding so subtle temp changes remain visible without jumping wildly
            float rangeMin = Math.Max(20f, minVal - 5f);
            float rangeMax = Math.Min(105f, Math.Max(rangeMin + 20f, maxVal + 6f));
            float span = Math.Max(1f, rangeMax - rangeMin);

            // Align recent points to the right edge so the graph grows naturally from right to left as samples accumulate
            int capacity = 60;
            float stepX = graphW / (capacity - 1);
            float startX = count >= capacity ? left : right - ((count - 1) * stepX);

            PointF[] pts = new PointF[count];
            for (int i = 0; i < count; i++)
            {
                float norm = (history[i] - rangeMin) / span;
                norm = Math.Max(0.04f, Math.Min(0.96f, norm));
                float px = startX + (i * stepX);
                float py = bottom - (norm * graphH);
                pts[i] = new PointF(px, py);
            }

            GraphicsState savedState = g.Save();
            try
            {
                using (GraphicsPath clipPath = CreateRoundedPath(cardRect, 8))
                {
                    g.SetClip(clipPath, CombineMode.Intersect);

                    // Subtle translucent vertical gradient fill under the curve
                    using (var areaPath = new GraphicsPath())
                    {
                        areaPath.AddLine(pts[0].X, bottom + 2f, pts[0].X, pts[0].Y);
                        if (count >= 3)
                            areaPath.AddCurve(pts, 0.25f);
                        else
                            areaPath.AddLines(pts);
                        areaPath.AddLine(pts[count - 1].X, pts[count - 1].Y, pts[count - 1].X, bottom + 2f);
                        areaPath.CloseFigure();

                        RectangleF gradBounds = new RectangleF(left, top, graphW, graphH + 4f);
                        using (var gradBrush = new LinearGradientBrush(
                            gradBounds,
                            Color.FromArgb(46, accent),
                            Color.FromArgb(4, accent),
                            LinearGradientMode.Vertical))
                        {
                            g.FillPath(gradBrush, areaPath);
                        }
                    }

                    // Crisp, discreet semi-transparent line
                    using (var linePen = new Pen(Color.FromArgb(115, accent), 1.4f))
                    {
                        linePen.LineJoin = LineJoin.Round;
                        if (count >= 3)
                            g.DrawCurve(linePen, pts, 0.25f);
                        else
                            g.DrawLines(linePen, pts);
                    }

                    // Tiny live point marker on the latest sample
                    PointF last = pts[count - 1];
                    using (var dotBrush = new SolidBrush(Color.FromArgb(170, accent)))
                    {
                        g.FillEllipse(dotBrush, last.X - 2f, last.Y - 2f, 4f, 4f);
                    }
                }
            }
            finally
            {
                g.Restore(savedState);
            }
        }

        private void DrawFanSegment(
            Graphics g,
            Rectangle rect,
            string label,
            bool active,
            bool hovered,
            Color activeBg,
            Color activeText,
            Font font)
        {
            if (active)
            {
                FillRoundedRect(g, rect, 4, activeBg);
                using (var boldFont = new Font(font, FontStyle.Bold))
                    DrawCenteredText(g, label, boldFont, activeText, rect);
            }
            else
            {
                if (hovered)
                    FillRoundedRect(g, rect, 4, ButtonBg);
                DrawCenteredText(g, label, font, hovered ? TextPrimary : TextSecondary, rect);
            }
        }

        private void DrawSensorRow(
            Graphics g,
            Rectangle rect,
            string leftText,
            float? tempC,
            string rightFallback,
            Font fontLabel,
            Font fontValue,
            Font fontSmall)
        {
            FillRoundedRect(g, rect, 5, RowColor);
            DrawText(g, leftText, fontLabel, TextSecondary, rect.X + 10, rect.Y + 5);

            if (tempC.HasValue)
            {
                string tStr = string.Format("{0:0}°C", tempC.Value);
                DrawTextRight(g, tStr, fontValue, GetThermalTextColor(tempC.Value), rect.Right - 10, rect.Y + 5);
            }
            else if (!string.IsNullOrEmpty(rightFallback))
            {
                DrawTextRight(g, rightFallback, fontSmall, TextMuted, rect.Right - 10, rect.Y + 6);
            }
        }

        private static Color GetThermalColor(float tempC, Color normalAccent)
        {
            if (tempC >= 85f) return HotAccent;
            if (tempC >= 72f) return WarmAccent;
            return normalAccent;
        }

        private static Color GetThermalTextColor(float tempC)
        {
            if (tempC >= 85f) return HotAccent;
            if (tempC >= 72f) return WarmAccent;
            return TextPrimary;
        }

        private static string ShortenCpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return name.Replace("Intel Core ", "").Replace("AMD Ryzen ", "Ryzen ").Trim();
        }

        private static string ShortenGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return name
                .Replace("NVIDIA ", "")
                .Replace(" with Max-Q Design", " Max-Q")
                .Replace("AMD Radeon ", "Radeon ")
                .Trim();
        }

        private static string TrimToWidth(Graphics g, string text, Font font, int maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (TextRenderer.MeasureText(text, font).Width <= maxWidth)
                return text;

            string s = text;
            while (s.Length > 3 && TextRenderer.MeasureText(s + "…", font).Width > maxWidth)
                s = s.Substring(0, s.Length - 1);
            return s + "…";
        }

        private static void DrawText(Graphics g, string text, Font font, Color color, int x, int y)
        {
            using (var b = new SolidBrush(color))
                g.DrawString(text, font, b, x, y);
        }

        private static void DrawTextRight(Graphics g, string text, Font font, Color color, int rightX, int y)
        {
            SizeF sz = g.MeasureString(text, font);
            using (var b = new SolidBrush(color))
                g.DrawString(text, font, b, rightX - sz.Width, y);
        }

        private static void DrawCenteredText(Graphics g, string text, Font font, Color color, Rectangle rect)
        {
            using (var b = new SolidBrush(color))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, font, b, rect, sf);
        }

        private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void FillRoundedRect(Graphics g, Rectangle rect, int radius, Color color)
        {
            using (var path = CreateRoundedPath(rect, radius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        private static void DrawRoundedRect(Graphics g, Rectangle rect, int radius, Pen pen)
        {
            using (var path = CreateRoundedPath(rect, radius))
                g.DrawPath(pen, path);
        }
    }
}

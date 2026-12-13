using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private sealed class HardwareUsageBar : Control
        {
            private readonly Color accent;
            private double? value;

            internal HardwareUsageBar(Color color)
            {
                accent = color;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            internal void SetValue(double? next)
            {
                value = HardwareText.UsageBar(next);
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                SoftSurfacePanel parent = Parent as SoftSurfacePanel;
                if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this); else base.OnPaintBackground(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Rectangle track = new Rectangle(0, 1, ClientSize.Width, Math.Max(4, ClientSize.Height - 3));
                using (SolidBrush background = new SolidBrush(Color.FromArgb(255, 20, 29, 44)))
                    e.Graphics.FillPath(background, RoundedRectangle(track, track.Height / 2));
                if (value.HasValue && value.Value > 0)
                {
                    Rectangle fill = new Rectangle(0, 1, Math.Max(track.Height, (int)Math.Round(track.Width * value.Value / 100.0)), track.Height);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(52, accent.R, accent.G, accent.B)))
                    using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(fill, Color.FromArgb(255, Math.Min(255, accent.R + 28), Math.Min(255, accent.G + 28), Math.Min(255, accent.B + 28)), accent, 90F))
                    {
                        Rectangle halo = new Rectangle(fill.Left, fill.Top - 1, fill.Width, fill.Height + 2);
                        e.Graphics.FillPath(glow, RoundedRectangle(halo, halo.Height / 2));
                        e.Graphics.FillPath(brush, RoundedRectangle(fill, fill.Height / 2));
                    }
                }
            }
        }

        private sealed class DriveOverviewPanel : Control
        {
            private List<DriveMetric> drives = new List<DriveMetric>();
            private AppLanguage language = AppLanguage.English;
            internal int DriveCount { get { return drives.Count; } }
            internal AppLanguage Language { get { return language; } set { language = value; Invalidate(); } }

            internal DriveOverviewPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            }

            internal void SetDrives(IList<DriveMetric> values, AppLanguage selectedLanguage)
            {
                drives = values == null ? new List<DriveMetric>() : values.ToList();
                language = selectedLanguage;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                SoftSurfacePanel parent = Parent as SoftSurfacePanel;
                if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this); else base.OnPaintBackground(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (drives.Count == 0)
                {
                    TextRenderer.DrawText(e.Graphics, Localization.Pair(language, "No fixed drives are available.", "Nu au fost găsite volume fixe disponibile."), Font, ClientRectangle, Color.FromArgb(168, 180, 178), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    return;
                }
                using (Font driveFont = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold))
                using (Font detailFont = new Font("Segoe UI", 8.5F))
                using (Font badgeFont = new Font("Segoe UI Semibold", 7F, FontStyle.Bold))
                {
                    for (int i = 0; i < drives.Count; i++)
                    {
                        DriveMetric drive = drives[i];
                        int top = 5 + i * 52;
                        TextRenderer.DrawText(e.Graphics, drive.Name, driveFont, new Rectangle(8, top, 70, 19), Color.FromArgb(239, 244, 241), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                        if (drive.IsSystem)
                        {
                            Rectangle badge = new Rectangle(78, top + 2, 55, 15);
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb(255, 24, 39, 36)))
                            using (Pen edge = new Pen(Color.FromArgb(170, 95, 173, 151)))
                            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(badge, 7))
                            {
                                e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path);
                            }
                            TextRenderer.DrawText(e.Graphics, Localization.Pair(language, "SYSTEM", "WINDOWS"), badgeFont, badge, Color.FromArgb(173, 235, 213), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                        }
                        string detail = HardwareText.DriveDetail(drive, language);
                        TextRenderer.DrawText(e.Graphics, detail, detailFont, new Rectangle(142, top, Math.Max(80, ClientSize.Width - 155), 19), Color.FromArgb(184, 197, 194), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                        Rectangle track = new Rectangle(8, top + 27, Math.Max(20, ClientSize.Width - 16), 9);
                        Color color = drive.Severity == 2 ? LiquidGlassTheme.Danger : drive.Severity == 1 ? LiquidGlassTheme.Warning : Color.FromArgb(255, 107, 197, 255);
                        using (SolidBrush back = new SolidBrush(Color.FromArgb(255, 20, 29, 44)))
                        using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(track, 5)) e.Graphics.FillPath(back, path);
                        double used = HardwareText.UsedFraction(drive);
                        if (used > 0)
                        {
                            Rectangle fill = new Rectangle(track.Left, track.Top, Math.Max(5, (int)Math.Round(track.Width * used)), track.Height);
                            using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(fill, Color.FromArgb(255, Math.Min(255, color.R + 23), Math.Min(255, color.G + 23), Math.Min(255, color.B + 23)), color, 90F))
                            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(fill, 5)) e.Graphics.FillPath(brush, path);
                        }
                    }
                }
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedRectangle(Rectangle rectangle, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height)));
            path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class LatencyChartPanel : Panel
    {
        private List<Sample> samples = new List<Sample>();
        private AppLanguage language = AppLanguage.English;
        public AppLanguage Language
        {
            get { return language; }
            set { if (language != value) { language = value; Invalidate(); } }
        }

        public LatencyChartPanel()
        {
            DoubleBuffered = true;
            BackColor = LiquidGlassTheme.WindowRaised;
            BorderStyle = BorderStyle.None;
        }

        public void SetSamples(IList<Sample> values)
        {
            samples = values == null ? new List<Sample>() : values.Skip(Math.Max(0, values.Count - 60)).ToList();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle plot = new Rectangle(48, 34, Math.Max(1, ClientSize.Width - 62), Math.Max(1, ClientSize.Height - 60));
            using (Pen pulse = new Pen(LiquidGlassTheme.Sapphire, 1.8F))
            {
                PointF[] glyph = { new PointF(8, 14), new PointF(13, 14), new PointF(17, 7), new PointF(22, 21), new PointF(27, 11), new PointF(32, 14) };
                e.Graphics.DrawLines(pulse, glyph);
            }
            using (Font titleFont = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartTitle"), titleFont, new Point(39, 3), LiquidGlassTheme.Text);
            double maximum = samples.SelectMany(delegate(Sample s) { return new double?[] { s.GatewayLatencyMs, s.InternetLatencyMs, s.Ipv6LatencyMs }; })
                .Where(delegate(double? v) { return v.HasValue; }).Select(delegate(double? v) { return v.Value; }).DefaultIfEmpty(50).Max();
            maximum = Math.Max(25, Math.Ceiling(maximum / 25.0) * 25.0);
            using (Pen gridPen = new Pen(Color.FromArgb(74, 83, 106, 138)))
            using (Pen gatewayPen = new Pen(LiquidGlassTheme.Sapphire, 2F))
            using (Pen internetPen = new Pen(LiquidGlassTheme.ChartViolet, 2F))
            using (Pen ipv6Pen = new Pen(LiquidGlassTheme.Good, 2F))
            using (Brush pointGateway = new SolidBrush(gatewayPen.Color))
            using (Brush pointInternet = new SolidBrush(internetPen.Color))
            using (Brush pointIpv6 = new SolidBrush(ipv6Pen.Color))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = plot.Bottom - plot.Height * i / 4F;
                    e.Graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    TextRenderer.DrawText(e.Graphics, (maximum * i / 4.0).ToString("0", CultureInfo.InvariantCulture), Font, new Point(5, (int)y - 7), LiquidGlassTheme.MutedText);
                }
                DrawSeries(e.Graphics, plot, maximum, gatewayPen, pointGateway, delegate(Sample s) { return s.GatewayLatencyMs; });
                DrawSeries(e.Graphics, plot, maximum, internetPen, pointInternet, delegate(Sample s) { return s.InternetLatencyMs; });
                DrawSeries(e.Graphics, plot, maximum, ipv6Pen, pointIpv6, delegate(Sample s) { return s.Ipv6LatencyMs; });
                int legend = Math.Max(55, ClientSize.Width - 230);
                TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartGateway"), Font, new Point(legend, 4), gatewayPen.Color);
                TextRenderer.DrawText(e.Graphics, "IPv4", Font, new Point(legend + 80, 4), internetPen.Color);
                TextRenderer.DrawText(e.Graphics, "IPv6", Font, new Point(legend + 135, 4), ipv6Pen.Color);
            }
            if (samples.Count == 0) TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartEmpty"), Font, plot, LiquidGlassTheme.MutedText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawSeries(Graphics graphics, Rectangle plot, double maximum, Pen pen, Brush brush, Func<Sample, double?> selector)
        {
            List<PointF> segment = new List<PointF>();
            using (Pen glow = new Pen(Color.FromArgb(42, pen.Color), 6F))
            using (Pen curve = new Pen(pen.Color, 2.4F))
            {
                for (int i = 0; i < samples.Count; i++)
                {
                    double? value = selector(samples[i]);
                    if (!value.HasValue)
                    {
                        DrawSmoothSegment(graphics, segment, glow, curve, brush);
                        segment.Clear();
                        continue;
                    }
                    float x = samples.Count == 1 ? plot.Left : plot.Left + plot.Width * i / (float)(samples.Count - 1);
                    float y = plot.Bottom - (float)Math.Min(maximum, value.Value) / (float)maximum * plot.Height;
                    segment.Add(new PointF(x, y));
                }
                DrawSmoothSegment(graphics, segment, glow, curve, brush);
            }
        }

        private static void DrawSmoothSegment(Graphics graphics, IList<PointF> points, Pen glow, Pen curve, Brush markers)
        {
            if (points == null || points.Count == 0) return;
            if (points.Count == 1)
            {
                graphics.FillEllipse(markers, points[0].X - 2F, points[0].Y - 2F, 4F, 4F);
                return;
            }
            if (points.Count == 2)
            {
                graphics.DrawLine(glow, points[0], points[1]);
                graphics.DrawLine(curve, points[0], points[1]);
                foreach (PointF point in points) graphics.FillEllipse(markers, point.X - 2F, point.Y - 2F, 4F, 4F);
                return;
            }
            PointF[] path = points.ToArray();
            graphics.DrawCurve(glow, path, 0.28F);
            graphics.DrawCurve(curve, path, 0.28F);
            foreach (PointF point in points) graphics.FillEllipse(markers, point.X - 2F, point.Y - 2F, 4F, 4F);
        }
    }
}

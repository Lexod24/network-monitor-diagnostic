using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class PerformanceWidgetForm : Form
    {
        internal const int CompactWidth = 422 + CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth;
        internal const int CompactWidthWithoutBattery = 381 + CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth;
        private readonly SystemHealthPage systemPage;
        private readonly MemoryManagementPage memoryPage;
        private readonly CompactPerformanceWidgetSurface surface;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly ContextMenuStrip contextMenu;
        private readonly ToolStripMenuItem pinItem;
        private readonly ToolTip optimizationTip;
        private string currentTooltip = String.Empty;
        private AppLanguage language;
        private long previousReceived;
        private long previousSent;
        private string previousInterface;
        private DateTime previousTrafficTime;
        private bool hasTrafficBaseline;
        private bool batteryAvailable;
        private int trafficSampleInProgress;

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus
        {
            internal byte AcLineStatus;
            internal byte BatteryFlag;
            internal byte BatteryLifePercent;
            internal byte Reserved;
            internal uint BatteryLifeTime;
            internal uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

        internal PerformanceWidgetForm(SystemHealthPage systemPage, MemoryManagementPage memoryPage, AppLanguage language)
        {
            this.systemPage = systemPage;
            this.memoryPage = memoryPage;
            this.language = language;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(CompactWidth, 58);
            MinimumSize = new Size(CompactWidthWithoutBattery, 58);
            MaximumSize = new Size(CompactWidth, 58);
            BackColor = Color.FromArgb(14, 15, 17);
            TopMost = true;

            surface = new CompactPerformanceWidgetSurface { Dock = DockStyle.Fill };
            Controls.Add(surface);
            contextMenu = new ContextMenuStrip
            {
                Renderer = new PearlWidgetMenuRenderer(),
                BackColor = Color.FromArgb(255, 13, 18, 27),
                ForeColor = Color.FromArgb(248, 249, 250),
                Font = new Font("Segoe UI", 9F),
                Padding = new Padding(4),
                ShowImageMargin = false,
                ShowCheckMargin = true,
                AutoClose = true
            };
            pinItem = new ToolStripMenuItem();
            pinItem.Padding = new Padding(8, 6, 12, 6);
            pinItem.ForeColor = Color.FromArgb(248, 249, 250);
            optimizationTip = new ToolTip { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 7000 };
            pinItem.Click += delegate { TopMost = !TopMost; UpdatePinItem(); };
            ToolStripMenuItem closeItem = new ToolStripMenuItem(Localization.Get(language, "Close"));
            closeItem.Padding = new Padding(8, 6, 12, 6);
            closeItem.ForeColor = Color.FromArgb(248, 249, 250);
            closeItem.Click += delegate { Close(); };
            contextMenu.Items.Add(pinItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(closeItem);
            contextMenu.Opening += delegate { UpdatePinItem(); closeItem.Text = Localization.Get(this.language, "Close"); };
            surface.ContextMenuStrip = contextMenu;
            surface.MouseDown += WidgetMouseDown;
            surface.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                surface.SetCloseHover(surface.IsCloseButton(e.Location));
                surface.SetOptimizeHover(surface.IsOptimizeButton(e.Location));
                UpdateHoverTooltip(e.Location);
            };
            surface.MouseLeave += delegate
            {
                surface.SetCloseHover(false);
                surface.SetOptimizeHover(false);
                UpdateHoverTooltip(new Point(-1, -1));
            };
            MouseDown += WidgetMouseDown;
            SizeChanged += delegate { UpdatePillRegion(); };

            systemPage.UsageUpdated += SystemUsageUpdated;
            refreshTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            refreshTimer.Tick += delegate { RefreshValues(); };
            FormClosed += delegate
            {
                refreshTimer.Stop();
                refreshTimer.Dispose();
                contextMenu.Dispose();
                optimizationTip.Dispose();
                systemPage.UsageUpdated -= SystemUsageUpdated;
            };
            RefreshValues();
            SetGameBoosterActive(systemPage.GameBoosterActive);
            UpdatePinItem();
            UpdatePillRegion();
            refreshTimer.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal AppLanguage Language
        {
            get { return language; }
            set
            {
                language = value;
                UpdatePinItem();
                SetGameBoosterActive(surface.GameBoosterActive);
            }
        }

        internal void SetGameBoosterActive(bool active)
        {
            surface.SetGameBoosterActive(active);
            surface.AccessibleName = Localization.Get(language, "PerformanceWidgetTitle");
            surface.AccessibleDescription = GameBoosterStatusText();
            if (surface.IsHandleCreated)
                UpdateHoverTooltip(surface.PointToClient(Cursor.Position));
        }

        private string GameBoosterStatusText()
        {
            return Localization.Get(language, surface.GameBoosterActive ? "WidgetGameBoosterActive" : "WidgetGameBoosterInactive");
        }

        private void UpdateHoverTooltip(Point location)
        {
            string text = String.Empty;
            if (surface.GameBoosterIndicatorBounds().Contains(location))
                text = GameBoosterStatusText();
            else if (surface.IsOptimizeButton(location))
                text = Localization.Pair(language, "Optimize now", "Optimizează acum");
            if (String.Equals(currentTooltip, text, StringComparison.Ordinal)) return;
            currentTooltip = text;
            optimizationTip.SetToolTip(surface, text);
        }

        private void WidgetMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point location = sender == surface ? e.Location : surface.PointToClient(Cursor.Position);
            if (surface.IsCloseButton(location))
            {
                Close();
                return;
            }
            if (surface.IsOptimizeButton(location))
            {
                string result = memoryPage == null ? Localization.Pair(language, "Optimize now", "Optimizează acum") : memoryPage.OptimizeFromWidget();
                optimizationTip.Show(result, surface, location.X, Math.Max(0, location.Y - 34), 6000);
                return;
            }
            GlassWindowEffects.BeginWindowDrag(this);
        }

        private void UpdatePinItem()
        {
            pinItem.Text = Localization.Get(language, TopMost ? "PerformanceWidgetPinned" : "PerformanceWidgetPin");
            pinItem.Checked = TopMost;
        }

        private void SystemUsageUpdated(double? cpu, double? gpu)
        {
            if (IsDisposed || surface.IsDisposed) return;
            surface.SetUsage(cpu, gpu);
        }

        private void RefreshValues()
        {
            if (IsDisposed || surface.IsDisposed) return;
            surface.SetUsage(systemPage.CurrentCpuUsage, systemPage.CurrentGpuUsage);
            surface.SetMemory(memoryPage == null ? null : memoryPage.CurrentUsagePercent);
            RefreshTraffic();
            RefreshBattery();
        }

        private void RefreshTraffic()
        {
            if (System.Threading.Interlocked.Exchange(ref trafficSampleInProgress, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                long received, sent;
                string interfaceId;
                bool available = NetworkProbe.TryGetPrimaryTrafficCounters(out received, out sent, out interfaceId);
                DateTime now = DateTime.UtcNow;
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || surface.IsDisposed) return;
                        UpdateTrafficValues(available, received, sent, interfaceId, now);
                    });
                }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref trafficSampleInProgress, 0); }
            });
        }

        private void UpdateTrafficValues(bool available, long received, long sent, string interfaceId, DateTime now)
        {
            if (!available)
            {
                hasTrafficBaseline = false;
                surface.SetRates("—", "—");
                return;
            }
            if (hasTrafficBaseline && String.Equals(interfaceId, previousInterface, StringComparison.Ordinal) && received >= previousReceived && sent >= previousSent)
            {
                double seconds = Math.Max(0.1, (now - previousTrafficTime).TotalSeconds);
                surface.SetRates(PerformanceWidgetFormatting.FormatRate((received - previousReceived) / seconds), PerformanceWidgetFormatting.FormatRate((sent - previousSent) / seconds));
            }
            else surface.SetRates("—", "—");
            previousReceived = received;
            previousSent = sent;
            previousInterface = interfaceId;
            previousTrafficTime = now;
            hasTrafficBaseline = true;
        }

        private void RefreshBattery()
        {
            SystemPowerStatus status;
            int? percent = null;
            bool available = false;
            try
            {
                if (GetSystemPowerStatus(out status) && status.BatteryFlag != 128 && status.BatteryLifePercent != 255 && status.BatteryLifePercent <= 100)
                {
                    available = true;
                    percent = status.BatteryLifePercent;
                }
            }
            catch { }
            if (available != batteryAvailable || Width != (available ? CompactWidth : CompactWidthWithoutBattery))
            {
                batteryAvailable = available;
                Width = batteryAvailable ? CompactWidth : CompactWidthWithoutBattery;
                Rectangle work = Screen.FromControl(this).WorkingArea;
                Left = Math.Max(work.Left + 8, Math.Min(Left, work.Right - Width - 8));
            }
            surface.SetBattery(percent);
        }

        private void UpdatePillRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            try
            {
                int diameter = ClientSize.Height;
                using (System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    path.AddArc(0, 0, diameter, diameter, 90, 180);
                    path.AddArc(ClientSize.Width - diameter, 0, diameter, diameter, 270, 180);
                    path.CloseFigure();
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }
    }
}

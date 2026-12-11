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
    internal static partial class SelfTests
    {
        private static void TestWorkspaceAndMaintenance(List<string> results)
        {
            bool workspaceSwitchFillsHost = false;
            try
            {
                using (Panel workspace = new Panel { Size = new Size(800, 600) })
                using (Panel header = new Panel { Dock = DockStyle.Top, Height = 100 })
                using (Panel host = new Panel { Dock = DockStyle.Fill })
                using (Panel oldPage = new Panel { Dock = DockStyle.Fill })
                using (Panel newPage = new Panel { Dock = DockStyle.Fill, Visible = false })
                {
                    workspace.Controls.Add(host);
                    workspace.Controls.Add(header);
                    host.Controls.Add(oldPage);
                    host.Controls.Add(newPage);
                    workspace.PerformLayout();
                    host.PerformLayout();
                    Control active = WorkspacePageTransition.Activate(oldPage, newPage, host, header, false);
                    workspaceSwitchFillsHost = active == newPage && !header.Visible && !oldPage.Visible && newPage.Visible &&
                        newPage.Bounds == host.ClientRectangle && host.ClientSize.Width > 500 && host.ClientSize.Height > 300;
                }
            }
            catch { workspaceSwitchFillsHost = false; }
            results.Add((workspaceSwitchFillsHost ? "PASS" : "FAIL") + " | workspace navigation fills page host | " + (workspaceSwitchFillsHost ? "switch hides the old page, recalculates the parent layout, and stretches the new page to the full content area" : "the selected page remained undersized or the header layout did not update"));
            bool bufferedWorkspaceBackground = false;
            try
            {
                using (LiquidBackdropPanel page = new LiquidBackdropPanel())
                using (BufferedWorkspacePanel host = new BufferedWorkspacePanel())
                using (Bitmap target = new Bitmap(320, 180))
                using (Graphics graphics = Graphics.FromImage(target))
                {
                    MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool pageBuffered = getStyle != null && (bool)getStyle.Invoke(page, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    bool hostBuffered = getStyle != null && (bool)getStyle.Invoke(host, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    Rectangle bounds = new Rectangle(0, 0, target.Width, target.Height);
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    FieldInfo backgroundField = typeof(LiquidBackdropPainter).GetField("Backgrounds", BindingFlags.Static | BindingFlags.NonPublic);
                    Dictionary<Size, Bitmap> backgrounds = backgroundField == null ? null : backgroundField.GetValue(null) as Dictionary<Size, Bitmap>;
                    Bitmap firstBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    Bitmap secondBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    bufferedWorkspaceBackground = pageBuffered && hostBuffered && firstBackground != null && Object.ReferenceEquals(firstBackground, secondBackground);
                }
            }
            catch { bufferedWorkspaceBackground = false; }
            results.Add((bufferedWorkspaceBackground ? "PASS" : "FAIL") + " | buffered page transitions and cached backdrop | " + (bufferedWorkspaceBackground ? "workspace and page use double buffering; repeated page paints reuse the rendered background" : "workspace buffering or background cache is missing"));
            bool resizeScalingIsDebounced = typeof(ResponsiveFontScaleController).GetField("resizeDebounce", BindingFlags.Instance | BindingFlags.NonPublic) != null &&
                typeof(ResponsiveFontScaleController).GetMethod("ScaleChildren", BindingFlags.Instance | BindingFlags.NonPublic) == null;
            results.Add((resizeScalingIsDebounced ? "PASS" : "FAIL") + " | responsive resize workload | " + (resizeScalingIsDebounced ? "font scaling is debounced and anchored control geometry is left to WinForms" : "resize path still recursively scales every child"));
            bool overviewMetricValuesVisible = false;
            try
            {
                using (TableLayoutPanel layout = new TableLayoutPanel { Size = new Size(800, 108), ColumnCount = 4, RowCount = 2, Padding = Padding.Empty })
                {
                    for (int i = 0; i < 4; i++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    List<Label> values = new List<Label>();
                    for (int row = 0; row < 2; row++)
                        for (int column = 0; column < 4; column++)
                        {
                            Label value;
                            MainForm.AddMetricCell(layout, column, row, "Metric", out value);
                            values.Add(value);
                        }
                    layout.CreateControl();
                    layout.PerformLayout();
                    foreach (Control cell in layout.Controls) cell.PerformLayout();
                    overviewMetricValuesVisible = values.All(delegate(Label value) { return value.Text == "—" && value.Height >= 14; });
                }
            }
            catch { }
            results.Add((overviewMetricValuesVisible ? "PASS" : "FAIL") + " | overview metric card value layout | " + (overviewMetricValuesVisible ? "both dashboard rows reserve enough height for the displayed values" : "metric values are clipped by their card rows"));
            bool helperImageSizePolicy = MemoryAdminHelperClient.IsValidHelperImageLength(11776) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(4096) && !MemoryAdminHelperClient.IsValidHelperImageLength(4095) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024) && !MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024 + 1);
            results.Add((helperImageSizePolicy ? "PASS" : "FAIL") + " | elevated helper image validation | " + (helperImageSizePolicy ? "accepts the compiled helper size and rejects out-of-range images" : "helper image size policy mismatch"));
            bool productIconValid = false;
            string productIconDetails = "icon not checked";
            try
            {
                string iconPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets", "NetworkMonitor.ico"));
                using (BinaryReader iconReader = new BinaryReader(File.OpenRead(iconPath)))
                {
                    ushort reserved = iconReader.ReadUInt16();
                    ushort type = iconReader.ReadUInt16();
                    ushort count = iconReader.ReadUInt16();
                    HashSet<int> sizes = new HashSet<int>();
                    bool entriesValid = reserved == 0 && type == 1 && count == 7;
                    for (int i = 0; i < count; i++)
                    {
                        int width = iconReader.ReadByte();
                        int height = iconReader.ReadByte();
                        iconReader.ReadBytes(2);
                        ushort planes = iconReader.ReadUInt16();
                        ushort bitsPerPixel = iconReader.ReadUInt16();
                        uint byteCount = iconReader.ReadUInt32();
                        uint offset = iconReader.ReadUInt32();
                        int size = width == 0 ? 256 : width;
                        sizes.Add(size);
                        entriesValid = entriesValid && height == width && planes == 1 && bitsPerPixel == 32 && byteCount > 0 && offset >= 6 + (16 * count) && offset + byteCount <= iconReader.BaseStream.Length;
                    }
                    int[] requiredIconSizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
                    productIconValid = entriesValid && requiredIconSizes.All(delegate(int size) { return sizes.Contains(size); });
                    productIconDetails = "reserved=" + reserved + ", type=" + type + ", frames=" + count + ", sizes=" + String.Join(",", sizes.OrderBy(delegate(int size) { return size; }).Select(delegate(int size) { return size.ToString(CultureInfo.InvariantCulture); }).ToArray());
                }
            }
            catch (Exception ex) { productIconDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((productIconValid ? "PASS" : "FAIL") + " | multi-resolution product icon | " + (productIconValid ? "ICO directory contains valid 32-bit frames for 16–256 px" : productIconDetails));
            DateTime cleanupCutoff = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            bool automaticCleanupPolicy =
                AutomaticCleanupPolicy.ShouldRunOnExit(1) &&
                !AutomaticCleanupPolicy.ShouldRunOnExit(0) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", true) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", true) &&
                AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cookies", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-history", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("unknown", false) &&
                AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(-1), cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff, cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(1), cleanupCutoff);
            results.Add((automaticCleanupPolicy ? "PASS" : "FAIL") + " | automatic exit cleanup safety policy | " + (automaticCleanupPolicy ? "only approved temp/cache categories qualify, browser cache waits for browsers to close, and age cutoff is strict" : "automatic cleanup eligibility or age boundary mismatch"));
            bool settingsTranslations = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese }.All(delegate(AppLanguage item)
            {
                return !String.IsNullOrWhiteSpace(Localization.Get(item, "StartWithWindows")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExit")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExitDetails"));
            });
            results.Add((settingsTranslations ? "PASS" : "FAIL") + " | startup and exit-cleanup settings labels | " + (settingsTranslations ? "all seven supported languages have translated labels and cleanup details" : "a settings translation is missing"));
            DateTime memoryNow = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Local);
            bool memoryPolicy = !MemoryOptimizerPolicy.ShouldOptimize(false, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 15, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-29), memoryNow, null, 5, false) &&
                MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-30), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, memoryNow.AddMinutes(-4), 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, true) &&
                MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "svchost") &&
                !MemoryOptimizerPolicy.CanTrimProcess(456, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(999, 999, 456, "ordinaryapp");
            results.Add((memoryPolicy ? "PASS" : "FAIL") + " | memory optimizer policy | " + (memoryPolicy ? "sustained threshold, cooldown, fullscreen pause, and protected-process exclusions enforced" : "memory optimizer policy mismatch"));
        }
    }
}

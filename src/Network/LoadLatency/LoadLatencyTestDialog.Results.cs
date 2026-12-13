using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NetworkMonitorApp
{
    internal sealed partial class LoadLatencyTestDialog
    {
        private void UpdateMetrics(LoadLatencyResult result)
        {
            if (result == null) return;
            unloadedValue.Text = FormatLatency(result.UnloadedLatencyMs);
            downloadValue.Text = FormatLatency(result.DownloadLoadedLatencyMs);
            uploadValue.Text = FormatLatency(result.UploadLoadedLatencyMs);
            downloadRateLabel.Text = result.DownloadMbps.HasValue ? result.DownloadMbps.Value.ToString("0.0", CultureInfo.CurrentCulture) + " Mbps" : "—";
            uploadRateLabel.Text = result.UploadMbps.HasValue ? result.UploadMbps.Value.ToString("0.0", CultureInfo.CurrentCulture) + " Mbps" : "—";
        }

        private static string FormatLatency(double? value)
        {
            return value.HasValue && !Double.IsNaN(value.Value) && !Double.IsInfinity(value.Value)
                ? value.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms" : "—";
        }

        private void Finish(string outcome, string status, IDictionary<string, object> data = null)
        {
            if (completed) return;
            completed = true;
            timeoutTimer.Stop();
            startupTimer.Stop();
            try { if (webView.CoreWebView2 != null) webView.CoreWebView2.Stop(); } catch { }
            Result = new LoadLatencyResult
            {
                Outcome = outcome,
                UnloadedLatencyMs = data == null ? (Result == null ? (double?)null : Result.UnloadedLatencyMs) : NullableNumber(data, "unloaded"),
                DownloadLoadedLatencyMs = data == null ? (Result == null ? (double?)null : Result.DownloadLoadedLatencyMs) : NullableNumber(data, "down"),
                UploadLoadedLatencyMs = data == null ? (Result == null ? (double?)null : Result.UploadLoadedLatencyMs) : NullableNumber(data, "up"),
                DownloadMbps = data == null ? (Result == null ? (double?)null : Result.DownloadMbps) : NullableNumber(data, "downloadMbps"),
                UploadMbps = data == null ? (Result == null ? (double?)null : Result.UploadMbps) : NullableNumber(data, "uploadMbps"),
                PayloadBytes = data == null ? (Result == null ? 0 : Result.PayloadBytes) : Integer(data, "payloadBytes"),
                DurationSeconds = data == null ? (DateTimeOffset.Now - startedAt).TotalSeconds : (NullableNumber(data, "durationSeconds") ?? (DateTimeOffset.Now - startedAt).TotalSeconds)
            };
            statusLabel.Text = status;
            cancelButton.Text = T("LoadClose");
            startButton.Enabled = false;
        }

        private void CancelTest()
        {
            if (completed) { DialogResult = DialogResult.OK; Close(); return; }
            if (!startRequested)
            {
                Result = new LoadLatencyResult { Outcome = "not-started", DurationSeconds = 0 };
                completed = true;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            try { if (webView.CoreWebView2 != null) webView.CoreWebView2.PostWebMessageAsString("cancel"); } catch { }
            Finish("cancelled", T("LoadCancelled"));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timeoutTimer.Stop();
                timeoutTimer.Dispose();
                startupTimer.Stop();
                startupTimer.Dispose();
                try { webView.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private static double? NullableNumber(IDictionary<string, object> values, string key)
        {
            object value;
            if (values == null || !values.TryGetValue(key, out value) || value == null) return null;
            double number;
            return Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !Double.IsNaN(number) && !Double.IsInfinity(number) ? (double?)number : null;
        }

        private static int Integer(IDictionary<string, object> values, string key)
        {
            double? number = NullableNumber(values, key);
            return number.HasValue ? (int)Math.Max(0, Math.Min(Int32.MaxValue, number.Value)) : 0;
        }

        private LoadLatencyResult ParseResult(string outcome, IDictionary<string, object> data)
        {
            return new LoadLatencyResult
            {
                Outcome = outcome,
                UnloadedLatencyMs = NullableNumber(data, "unloaded"),
                DownloadLoadedLatencyMs = NullableNumber(data, "down"),
                UploadLoadedLatencyMs = NullableNumber(data, "up"),
                DownloadMbps = NullableNumber(data, "downloadMbps"),
                UploadMbps = NullableNumber(data, "uploadMbps"),
                PayloadBytes = Integer(data, "payloadBytes"),
                DurationSeconds = NullableNumber(data, "durationSeconds") ?? (DateTimeOffset.Now - startedAt).TotalSeconds
            };
        }

        private string T(string key) { return Localization.Get(language, key); }

        private static string LimitDiagnostic(string value)
        {
            string safe = (value ?? String.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            return safe.Length <= 240 ? safe : safe.Substring(0, 240);
        }
    }
}

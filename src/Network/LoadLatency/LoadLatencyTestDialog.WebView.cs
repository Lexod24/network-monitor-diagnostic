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
        private async void StartTestClicked(object sender, EventArgs e)
        {
            if (startRequested || started || completed) return;
            startRequested = true;
            startButton.Enabled = false;
            statusLabel.Text = T("LoadConnecting");
            bool canStart = true;
            try { if (beforeStart != null) canStart = await beforeStart(); }
            catch { canStart = false; }
            if (IsDisposed || completed) return;
            if (!canStart)
            {
                startRequested = false;
                startButton.Enabled = true;
                statusLabel.Text = T("LoadProbeBusy");
                return;
            }

            startedAt = DateTimeOffset.Now;
            startupTimer.Start();
            try
            {
                WebView2EmbeddedRuntime.PrepareNativeLoader();
                await webView.EnsureCoreWebView2Async();
                if (completed || IsDisposed) return;
                bool allowInitialBootstrapNavigation = true;
                bool bootstrapDocumentReady = false;
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                webView.CoreWebView2.Settings.IsZoomControlEnabled = false;
                webView.CoreWebView2.NavigationCompleted += async delegate(object navigationSender, CoreWebView2NavigationCompletedEventArgs args)
                {
                    if (completed || IsDisposed) return;
                    if (!args.IsSuccess)
                    {
                        startupDiagnostic = "Cloudflare bootstrap navigation failed: " + args.WebErrorStatus.ToString();
                        if (startRequested && !started) Finish("unavailable", T("LoadStartFailed") + " " + startupDiagnostic);
                        return;
                    }
                    if (bootstrapDocumentReady) return;
                    Uri currentUri;
                    if (!Uri.TryCreate(webView.Source == null ? null : webView.Source.ToString(), UriKind.Absolute, out currentUri) ||
                        !String.Equals(currentUri.AbsoluteUri, LoadLatencyTestPolicy.BootstrapUri, StringComparison.OrdinalIgnoreCase)) return;
                    bootstrapDocumentReady = true;
                    try
                    {
                        string document = LoadLatencyTestPolicy.BuildModule(language);
                        string writeDocument = "document.open();document.write(" + new JavaScriptSerializer().Serialize(document) + ");document.close();";
                        await webView.CoreWebView2.ExecuteScriptAsync(writeDocument);
                    }
                    catch (Exception ex)
                    {
                        startupDiagnostic = "Could not initialize the same-origin test page: " + LimitDiagnostic(ex.Message);
                        if (startRequested && !started) Finish("unavailable", T("LoadStartFailed") + " " + startupDiagnostic);
                    }
                };
                webView.CoreWebView2.NavigationStarting += delegate(object navigationSender, CoreWebView2NavigationStartingEventArgs args)
                {
                    if (allowInitialBootstrapNavigation && String.Equals(args.Uri, LoadLatencyTestPolicy.BootstrapUri, StringComparison.OrdinalIgnoreCase))
                    {
                        allowInitialBootstrapNavigation = false;
                        return;
                    }
                    Uri uri;
                    if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out uri) || uri.Scheme != "about")
                    {
                        args.Cancel = true;
                        startupDiagnostic = "Blocked unexpected navigation: " + LimitDiagnostic(args.Uri);
                    }
                };
                webView.CoreWebView2.NewWindowRequested += delegate(object windowSender, CoreWebView2NewWindowRequestedEventArgs args) { args.Handled = true; };
                webView.CoreWebView2.WebMessageReceived += WebMessageReceived;
                webView.CoreWebView2.Navigate(LoadLatencyTestPolicy.BootstrapUri);
            }
            catch (Exception ex)
            {
                if (completed || IsDisposed) return;
                Result = new LoadLatencyResult { Outcome = "unavailable", DurationSeconds = (DateTimeOffset.Now - startedAt).TotalSeconds };
                statusLabel.Text = T("LoadRuntimeUnavailable") + " " + LimitDiagnostic(ex.Message);
                cancelButton.Text = T("LoadClose");
                completed = true;
                startupTimer.Stop();
                startButton.Enabled = false;
            }
        }

        private void WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                Uri source;
                Uri expected = new Uri(LoadLatencyTestPolicy.BootstrapUri);
                if (!Uri.TryCreate(e.Source, UriKind.Absolute, out source) ||
                    !String.Equals(source.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(source.Host, expected.Host, StringComparison.OrdinalIgnoreCase) ||
                    source.Port != expected.Port ||
                    !String.Equals(source.AbsolutePath, expected.AbsolutePath, StringComparison.Ordinal) ||
                    !String.IsNullOrEmpty(source.Query) || !String.IsNullOrEmpty(source.Fragment) || !String.IsNullOrEmpty(source.UserInfo)) return;
                string message = e.TryGetWebMessageAsString();
                if (String.IsNullOrEmpty(message) || message.Length > 128 * 1024) return;
                IDictionary<string, object> data = new JavaScriptSerializer().DeserializeObject(message) as IDictionary<string, object>;
                if (data == null) return;
                string type = data.ContainsKey("type") ? Convert.ToString(data["type"], CultureInfo.InvariantCulture) : String.Empty;
                if (type == "boot-error")
                {
                    startupDiagnostic = LimitDiagnostic(data.ContainsKey("message") ? Convert.ToString(data["message"], CultureInfo.InvariantCulture) : "Embedded page script failed.");
                    if (!completed && startRequested)
                        Finish(started ? "failed" : "unavailable", (started ? T("LoadFailed") : T("LoadStartFailed")) + " WebView2: " + startupDiagnostic, data);
                    return;
                }
                if (type == "ready")
                {
                    if (!startRequested || completed) return;
                    startupTimer.Stop();
                    started = true;
                    startedAt = DateTimeOffset.Now;
                    timeoutTimer.Start();
                    webView.CoreWebView2.PostWebMessageAsString("start");
                    return;
                }
                if (type == "started") { statusLabel.Text = T("LoadRunning"); return; }
                if (type == "phase")
                {
                    string phase = data.ContainsKey("phase") ? Convert.ToString(data["phase"], CultureInfo.InvariantCulture) : String.Empty;
                    statusLabel.Text = T(phase == "download" ? "LoadDownloadPhase" : (phase == "upload" ? "LoadUploadPhase" : "LoadLatencyPhase"));
                    return;
                }
                if (type == "progress") { Result = ParseResult("running", data); UpdateMetrics(Result); return; }
                if (type == "failed")
                {
                    string detail = data.ContainsKey("message") ? LimitDiagnostic(Convert.ToString(data["message"], CultureInfo.InvariantCulture)) : String.Empty;
                    Finish("failed", T("LoadFailed") + (String.IsNullOrWhiteSpace(detail) ? String.Empty : " " + detail), data);
                    return;
                }
                if (type == "timeout") { Finish("timeout", T("LoadTimeout"), data); return; }
                if (type == "finished")
                {
                    Result = ParseResult("completed", data);
                    UpdateMetrics(Result);
                    Finish("completed", T("LoadFinished"), data);
                }
            }
            catch { Finish("failed", T("LoadFailed")); }
        }
    }
}

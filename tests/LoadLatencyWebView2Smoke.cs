using System;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NetworkMonitorApp;

internal static class LoadLatencyWebView2Smoke
{
    private static int exitCode = 1;
    private static readonly StringBuilder diagnostics = new StringBuilder();

    [STAThread]
    private static int Main()
    {
        // Install the embedded-assembly resolver before JIT-compiling a method that
        // references WebView2 types, matching the production app startup order.
        WebView2EmbeddedRuntime.RegisterAssemblyResolver();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (SmokeForm form = new SmokeForm()) Application.Run(form);
        Console.WriteLine(diagnostics.ToString());
        return exitCode;
    }

    private sealed class SmokeForm : Form
    {
        private readonly WebView2 view;
        private readonly Timer timeout;
        private bool bootstrapLoaded;

        internal SmokeForm()
        {
            Text = "Local load-test WebView2 smoke test";
            Width = 720;
            Height = 480;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            view = new WebView2 { Location = new System.Drawing.Point(-2, -2), Size = new System.Drawing.Size(1, 1), Visible = false };
            timeout = new Timer { Interval = 15000 };
            Controls.Add(view);
            timeout.Tick += delegate
            {
                diagnostics.AppendLine("Timed out waiting for the local module ready message.");
                Close();
            };
            Shown += InitializeWebView;
        }

        private async void InitializeWebView(object sender, EventArgs args)
        {
            timeout.Start();
            try
            {
                WebView2EmbeddedRuntime.PrepareNativeLoader();
                await view.EnsureCoreWebView2Async();
                bool allowInitialBootstrap = true;
                view.CoreWebView2.NavigationStarting += delegate(object navigationSender, CoreWebView2NavigationStartingEventArgs navigationArgs)
                {
                    if (allowInitialBootstrap && String.Equals(navigationArgs.Uri, LoadLatencyTestPolicy.BootstrapUri, StringComparison.OrdinalIgnoreCase))
                    {
                        allowInitialBootstrap = false;
                        diagnostics.AppendLine("Allowed the fixed Cloudflare same-origin bootstrap page.");
                        return;
                    }
                    Uri uri;
                    if (!Uri.TryCreate(navigationArgs.Uri, UriKind.Absolute, out uri) || uri.Scheme != "about")
                    {
                        navigationArgs.Cancel = true;
                        diagnostics.AppendLine("Blocked navigation: " + navigationArgs.Uri);
                    }
                    else diagnostics.AppendLine("Allowed navigation: " + navigationArgs.Uri);
                };
                view.CoreWebView2.NavigationCompleted += delegate(object navigationSender, CoreWebView2NavigationCompletedEventArgs navigationArgs)
                {
                    if (!navigationArgs.IsSuccess) diagnostics.AppendLine("Navigation error: " + navigationArgs.WebErrorStatus);
                };
                view.CoreWebView2.NavigationCompleted += async delegate(object navigationSender, CoreWebView2NavigationCompletedEventArgs navigationArgs)
                {
                    if (!navigationArgs.IsSuccess || bootstrapLoaded) return;
                    Uri current;
                    if (!Uri.TryCreate(view.Source == null ? null : view.Source.ToString(), UriKind.Absolute, out current) ||
                        !String.Equals(current.AbsoluteUri, LoadLatencyTestPolicy.BootstrapUri, StringComparison.OrdinalIgnoreCase)) return;
                    bootstrapLoaded = true;
                    string page = "<!doctype html><html><body><script>window.chrome.webview.postMessage(JSON.stringify({type:'ready',origin:location.origin}));</script></body></html>";
                    string writePage = "document.open();document.write(" + new JavaScriptSerializer().Serialize(page) + ");document.close();";
                    await view.CoreWebView2.ExecuteScriptAsync(writePage);
                };
                view.CoreWebView2.WebMessageReceived += delegate(object messageSender, CoreWebView2WebMessageReceivedEventArgs messageArgs)
                {
                    string message = messageArgs.TryGetWebMessageAsString();
                    if (message != null && message.IndexOf("boot-error", StringComparison.Ordinal) >= 0)
                    {
                        diagnostics.AppendLine("Page startup error: " + message);
                        timeout.Stop();
                        Close();
                    }
                    else if (message != null && message.Contains("\"type\":\"ready\"") && message.Contains("\"origin\":\"https://speed.cloudflare.com\""))
                    {
                        exitCode = 0;
                        diagnostics.AppendLine("PASS: hidden WebView2 loaded the fixed Cloudflare bootstrap page, preserved its same-origin context through document replacement, and sent ready; no measurement payload was sent.");
                        timeout.Stop();
                        Close();
                    }
                    else if (message != null && message.Contains("\"type\":\"ready\""))
                    {
                        diagnostics.AppendLine("FAIL: the injected page did not retain the Cloudflare origin: " + message);
                        timeout.Stop();
                        Close();
                    }
                    else diagnostics.AppendLine("Web message: " + message);
                };
                view.CoreWebView2.Navigate(LoadLatencyTestPolicy.BootstrapUri);
            }
            catch (Exception ex)
            {
                diagnostics.AppendLine("Initialization error: " + ex);
                timeout.Stop();
                Close();
            }
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DatabaseNavigatorForMySQL
{
    public class MainForm : Form
    {
        private const string AppTitle = "Database Navigator for MySQL";

        private readonly LocalWebHost _host;
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };

        public MainForm(LocalWebHost host)
        {
            _host = host;
            Text = BuildWindowTitle(ConnectionConfigStore.GetActive());
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Size = new Size(1280, 820);
            MinimumSize = new Size(920, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(_web);

            NativeUi.Owner = this;
            ConnectionConfigStore.ActiveConnectionChanged += OnActiveConnectionChanged;

            Load += async (s, e) =>
            {
                try { await InitWebViewAsync(); }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not start the WebView2 Runtime:\n\n" + ex.Message +
                        "\n\nPlease ensure Microsoft Edge WebView2 Runtime is installed.",
                        AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Close();
                }
            };
            FormClosing += OnFormClosing;
            FormClosed += (s, e) => ConnectionConfigStore.ActiveConnectionChanged -= OnActiveConnectionChanged;
        }

        private async Task InitWebViewAsync()
        {
            // Explicit user data folder: the default is beside the .exe, which fails in Program Files.
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(AppPaths.DataDir, "WebView2Data"));
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;

            // Lock down browser chrome while keeping text selection and Ctrl+C working.
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;

            await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                window.addEventListener('keydown', function (e) {
                    if ((e.ctrlKey || e.metaKey) && e.code === 'KeyP') e.preventDefault();
                }, true);");

#if DEBUG
            if (Environment.GetEnvironmentVariable("DBNAV_DEVTOOLS") == "1") core.OpenDevToolsWindow();
#else
            core.Settings.AreDevToolsEnabled = false;
#endif

            // Keep navigation inside the app; open real web links in the default browser.
            core.NavigationStarting += (s, e) =>
            {
                if (e.Uri.StartsWith(_host.BaseUrl + "/", StringComparison.OrdinalIgnoreCase)) return;
                e.Cancel = true;
                OpenExternal(e.Uri);
            };
            core.NewWindowRequested += (s, e) => { e.Handled = true; OpenExternal(e.Uri); };

            // Per-launch, per-port token cookie, set before the first request.
            var cookie = core.CookieManager.CreateCookie(_host.TokenCookie, _host.Token, "127.0.0.1", "/");
            cookie.IsHttpOnly = true;
            cookie.SameSite = CoreWebView2CookieSameSiteKind.Strict;
            core.CookieManager.AddOrUpdateCookie(cookie);

            core.Navigate(_host.BaseUrl + "/");
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.UserClosing || WebApp.PendingBackgroundWorkItems == 0) return;

            var answer = MessageBox.Show(this,
                "A backup or restore is still running. Closing now stops it and leaves it incomplete.\n\nClose anyway?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            e.Cancel = answer != DialogResult.Yes;
        }

        // Raised on a request worker thread. BeginInvoke never blocks it.
        private void OnActiveConnectionChanged(obConnectionProfile profile)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)(() => Text = BuildWindowTitle(profile)));
        }

        private static string BuildWindowTitle(obConnectionProfile profile) => profile == null
            ? AppTitle + " - No Connection"
            : $"{AppTitle} - Connection: {profile.DisplayAddress} ({profile.Name})";

        private static void OpenExternal(string uri)
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") && !u.IsLoopback)
                Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        }
    }
}

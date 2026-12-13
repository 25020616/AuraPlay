using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace AuraPlay
{
    /// <summary>
    /// Full-monitor WebView2 host attached directly behind Windows Desktop icons (Progman Raised Desktop on Win11 24H2/25H2, WorkerW fallback on Win10).
    /// Renders the live music background, ambient edge glow, condensed clock, and synced lyrics directly as your PC wallpaper.
    /// </summary>
    internal sealed class DesktopWallpaperForm : Form
    {
        private readonly WebView2 _webView;
        private readonly string _uiDir;
        private readonly Action<string> _onReady;
        private bool _ready;
        private bool _attached;
        private bool _wantSuspended;

        public string AttachMode { get; private set; } = "Detached";
        public bool IsWebViewSuspended => _wantSuspended || (_webView?.CoreWebView2?.IsSuspended == true);

        public DesktopWallpaperForm(string uiDir, Action<string> onReady)
        {
            _uiDir = uiDir;
            _onReady = onReady;

            var bounds = Screen.PrimaryScreen.Bounds;
            Text = "AuraPlay Live Wallpaper";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.FromArgb(9, 9, 12);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(9, 9, 12)
            };
            Controls.Add(_webView);

            Load += OnFormLoad;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        protected override bool ShowWithoutActivation => true;

        private async void OnFormLoad(object sender, EventArgs e)
        {
            try
            {
                var b = Screen.PrimaryScreen.Bounds;
                AttachMode = NativeWin32.AttachWindowToDesktop(Handle, b.X, b.Y, b.Width, b.Height);
                _attached = true;

                await WebViewHostHelper.ConfigureWebViewAsync(
                    _webView,
                    _uiDir,
                    OnWebMessage,
                    "https://app.auraplay.local/index.html?mode=wallpaper");
            }
            catch { }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var msg = JsonUtil.DeserializeDict(e.WebMessageAsJson);
                if (msg.ContainsKey("type") && Convert.ToString(msg["type"]) == "ready")
                {
                    _ready = true;
                    _onReady?.Invoke(AttachMode);
                }
            }
            catch { }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (IsDisposed || !_attached) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    var b = Screen.PrimaryScreen.Bounds;
                    AttachMode = NativeWin32.AttachWindowToDesktop(Handle, b.X, b.Y, b.Width, b.Height);
                }));
            }
            catch { }
        }

        public async void SuspendWebViewAsync()
        {
            _wantSuspended = true;
            try
            {
                if (_ready && !IsDisposed && _webView?.CoreWebView2 != null && !_webView.CoreWebView2.IsSuspended)
                {
                    _webView.CoreWebView2.PostWebMessageAsJson("{\"type\":\"perfMode\",\"throttled\":true}");
                }
                await Task.Delay(50);
                if (!_wantSuspended || IsDisposed || _webView?.CoreWebView2 == null) return;
                _webView.Visible = false;
                if (!_webView.CoreWebView2.IsSuspended)
                    await _webView.CoreWebView2.TrySuspendAsync();
            }
            catch { }
        }

        public void ResumeWebView()
        {
            _wantSuspended = false;
            try
            {
                if (IsDisposed || _webView == null) return;
                if (!_webView.Visible) _webView.Visible = true;
                if (_webView.CoreWebView2 != null && _webView.CoreWebView2.IsSuspended)
                    _webView.CoreWebView2.Resume();
            }
            catch { }
        }

        public void PostJson(string json)
        {
            if (!_ready || _wantSuspended || IsDisposed || _webView?.CoreWebView2 == null || _webView.CoreWebView2.IsSuspended) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke((Action)(() => PostJson(json)));
                else
                    _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            try
            {
                if (_attached && Handle != IntPtr.Zero)
                {
                    NativeWin32.SetParent(Handle, IntPtr.Zero);
                    NativeWin32.RefreshDesktopWallpaper();
                }
            }
            catch { }
            base.OnFormClosing(e);
        }
    }
}

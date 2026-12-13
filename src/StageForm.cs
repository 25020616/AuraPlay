using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AuraPlay
{
    /// <summary>
    /// Frameless Spatial Liquid Glass Cinema Stage window (supports both sleek resizable borderless window and true edge-to-edge Fullscreen).
    /// </summary>
    internal sealed class StageForm : Form
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        private readonly WebView2 _webView;
        private readonly string _uiDir;
        private readonly Action<string> _onMessage;
        private readonly Action _onMinimizeToMini;
        private bool _ready;
        private bool _wantSuspended;
        private bool _isFullscreen;
        private Rectangle _restoreBounds;

        public bool IsFullscreen => _isFullscreen;
        public bool AllowRealClose { get; set; }
        public bool IsWebViewSuspended => _wantSuspended || (_webView?.CoreWebView2?.IsSuspended == true);

        public StageForm(
            string uiDir,
            Action<string> onMessage,
            Action onMinimizeToMini,
            Icon icon)
        {
            _uiDir = uiDir;
            _onMessage = onMessage;
            _onMinimizeToMini = onMinimizeToMini;

            Text = "AuraPlay — Spatial Spotify Stage";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(920, 580);
            BackColor = Color.FromArgb(9, 9, 12);
            Icon = icon;
            Padding = new Padding(0);

            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(1380, Math.Max(1040, (int)(wa.Width * 0.82)));
            int h = Math.Min(840, Math.Max(640, (int)(wa.Height * 0.82)));
            Size = new Size(w, h);
            _restoreBounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(9, 9, 12)
            };
            Controls.Add(_webView);

            Load += OnFormLoad;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWin32.ApplyDarkGlassFrame(Handle, rounded: !_isFullscreen, acrylic: false, borderColorBgr: 0x002E2C2A);
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            try
            {
                await WebViewHostHelper.ConfigureWebViewAsync(
                    _webView,
                    _uiDir,
                    OnWebMessage,
                    "https://app.auraplay.local/index.html?mode=stage");
            }
            catch { }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string raw = e.WebMessageAsJson;
            try
            {
                var msg = JsonUtil.DeserializeDict(raw);
                if (msg.ContainsKey("type") && Convert.ToString(msg["type"]) == "ready")
                    _ready = true;
            }
            catch { }
            _onMessage?.Invoke(raw);
        }

        public void ToggleFullscreen()
        {
            if (_isFullscreen)
            {
                _isFullscreen = false;
                Bounds = _restoreBounds;
                NativeWin32.ApplyDarkGlassFrame(Handle, rounded: true, acrylic: false, borderColorBgr: 0x002E2C2A);
            }
            else
            {
                _restoreBounds = Bounds;
                _isFullscreen = true;
                var scr = Screen.FromControl(this).Bounds;
                Bounds = scr;
                NativeWin32.ApplyDarkGlassFrame(Handle, rounded: false, acrylic: false, borderColorBgr: 0x00000000);
            }
            PostJson(JsonUtil.Serialize(new { type = "windowState", fullscreen = _isFullscreen }));
        }

        public void BeginDrag()
        {
            if (_isFullscreen) return;
            NativeWin32.BeginWindowDrag(Handle);
        }

        public async void SuspendWebViewAsync()
        {
            _wantSuspended = true;
            try
            {
                if (_ready && !IsDisposed && _webView?.CoreWebView2 != null && !_webView.CoreWebView2.IsSuspended)
                {
                    _webView.CoreWebView2.PostWebMessageAsJson("{\"type\":\"suspendBackdrop\"}");
                }
                await Task.Delay(75);
                if (!_wantSuspended || Visible || IsDisposed || _webView?.CoreWebView2 == null) return;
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
                if (IsDisposed || _webView?.CoreWebView2 == null) return;
                if (_webView.CoreWebView2.IsSuspended)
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

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && !_isFullscreen)
            {
                base.WndProc(ref m);
                Point pt = PointToClient(new Point(m.LParam.ToInt32()));
                const int grip = 7;
                bool l = pt.X <= grip, r = pt.X >= ClientSize.Width - grip;
                bool t = pt.Y <= grip, b = pt.Y >= ClientSize.Height - grip;
                if (t && l) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (t && r) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (b && l) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (b && r) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (l) { m.Result = (IntPtr)HTLEFT; return; }
                if (r) { m.Result = (IntPtr)HTRIGHT; return; }
                if (t) { m.Result = (IntPtr)HTTOP; return; }
                if (b) { m.Result = (IntPtr)HTBOTTOM; return; }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                _onMinimizeToMini?.Invoke();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}

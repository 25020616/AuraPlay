using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AuraPlay
{
    /// <summary>
    /// Compact, everyday-vibe draggable floating Mini-Player.
    /// Docks cleanly to bottom-right by default, drags freely anywhere across monitors with magnetic corner snapping,
    /// and uses native Windows 11 DWM rounded corners + dark glass backdrop.
    /// </summary>
    internal sealed class MiniPlayerForm : Form
    {
        public const int BaseLogicalWidth = 396;
        public const int BaseLogicalHeight = 118;

        private readonly WebView2 _webView;
        private readonly string _uiDir;
        private readonly Action<string> _onMessage;
        private readonly Action<int, int> _onPositionSaved;
        private bool _ready;
        private bool _wantSuspended;
        private bool _initializedPos;
        private bool _suppressSave;

        public bool IsWebViewSuspended => _wantSuspended || (_webView?.CoreWebView2?.IsSuspended == true);

        private int ScaleDpi(int logicalPx)
        {
            // Use native Win32 GetDpiForWindow (Per-Monitor V2 accurate!) instead of .NET 4.8 Form.DeviceDpi
            // which silently returns 96 after handle creation and under-scales dynamic height at 125%/150% DPI!
            float dpi = NativeWin32.GetWindowDpi(IsHandleCreated ? Handle : IntPtr.Zero);
            return (int)Math.Round(logicalPx * (dpi / 96f));
        }

        public MiniPlayerForm(
            string uiDir,
            Action<string> onMessage,
            Action<int, int> onPositionSaved,
            AppSettings settings)
        {
            _uiDir = uiDir;
            _onMessage = onMessage;
            _onPositionSaved = onPositionSaved;

            Text = "AuraPlay Mini";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(ScaleDpi(BaseLogicalWidth), ScaleDpi(BaseLogicalHeight));
            TopMost = settings.miniAlwaysOnTop;
            BackColor = Color.FromArgb(10, 10, 13);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(10, 10, 13)
            };
            Controls.Add(_webView);

            ApplySavedOrDefaultPosition(settings);

            Load += OnFormLoad;
            ResizeEnd += OnDragFinished;
            Move += OnFormMoved;
        }

        private void UpdateRoundedShape()
        {
            if (!IsHandleCreated || IsDisposed) return;
            // Generous 26px Apple-pill rounded corners (matches mini.css border-radius: 26px!)
            NativeWin32.ApplyCustomRoundedRegion(Handle, Width, Height, ScaleDpi(26));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateRoundedShape();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRoundedShape();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= (int)NativeWin32.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        private void ApplySavedOrDefaultPosition(AppSettings settings)
        {
            _suppressSave = true;
            try
            {
                if (settings.miniX > -90000 && settings.miniY > -90000)
                {
                    var pt = new Point(settings.miniX, settings.miniY);
                    if (IsOnAnyScreen(new Rectangle(pt, Size)))
                    {
                        Location = pt;
                        _initializedPos = true;
                        return;
                    }
                }
                DockBottomRight();
                _initializedPos = true;
            }
            finally
            {
                _suppressSave = false;
            }
        }

        private static bool IsOnAnyScreen(Rectangle rect)
        {
            foreach (var scr in Screen.AllScreens)
            {
                if (scr.WorkingArea.IntersectsWith(rect)) return true;
            }
            return false;
        }

        public void DockBottomRight()
        {
            _suppressSave = true;
            try
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - 18, wa.Bottom - Height - 18);
            }
            finally
            {
                _suppressSave = false;
            }
            _onPositionSaved?.Invoke(Location.X, Location.Y);
        }

        public void SetCompactHeight(int logicalHeight)
        {
            int clamped = ScaleDpi(Math.Max(104, Math.Min(240, logicalHeight)));
            if (Height == clamped) return;

            // Anchor bottom edge cleanly when near the bottom of the screen!
            // Single atomic SetBounds prevents 1-frame vertical jump during smooth hover expand/collapse.
            var wa = Screen.FromControl(this).WorkingArea;
            int margin = ScaleDpi(18);
            bool nearBottom = Math.Abs(Bottom - (wa.Bottom - margin)) < ScaleDpi(56) || Bottom >= wa.Bottom - ScaleDpi(44);
            int delta = clamped - Height;
            int nextTop = nearBottom ? Math.Max(wa.Top + ScaleDpi(12), Top - delta) : Top;
            if (nextTop + clamped > wa.Bottom - ScaleDpi(6))
                nextTop = Math.Max(wa.Top + ScaleDpi(6), wa.Bottom - clamped - ScaleDpi(6));
            _suppressSave = true;
            try
            {
                SetBounds(Left, nextTop, Width, clamped);
            }
            finally
            {
                _suppressSave = false;
            }
        }

        public void BeginDrag()
        {
            NativeWin32.BeginWindowDrag(Handle);
            SnapToNearestEdgeIfClose();
        }

        private void SnapToNearestEdgeIfClose()
        {
            if (!_initializedPos || IsDisposed) return;
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Left, y = Top;
            const int margin = 16;
            const int snapDist = 26;

            if (Math.Abs(x - (wa.Left + margin)) < snapDist) x = wa.Left + margin;
            else if (Math.Abs((x + Width) - (wa.Right - margin)) < snapDist) x = wa.Right - Width - margin;

            if (Math.Abs(y - (wa.Top + margin)) < snapDist) y = wa.Top + margin;
            else if (Math.Abs((y + Height) - (wa.Bottom - margin)) < snapDist) y = wa.Bottom - Height - margin;

            // Keep inside working area
            x = Math.Max(wa.Left + 6, Math.Min(wa.Right - Width - 6, x));
            y = Math.Max(wa.Top + 6, Math.Min(wa.Bottom - Height - 6, y));

            if (x != Left || y != Top)
                Location = new Point(x, y);

            _onPositionSaved?.Invoke(Location.X, Location.Y);
        }

        private void OnDragFinished(object sender, EventArgs e)
        {
            SnapToNearestEdgeIfClose();
        }

        private void OnFormMoved(object sender, EventArgs e)
        {
            if (!_initializedPos || _suppressSave || !Visible) return;
            _onPositionSaved?.Invoke(Location.X, Location.Y);
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            try
            {
                await WebViewHostHelper.ConfigureWebViewAsync(
                    _webView,
                    _uiDir,
                    OnWebMessage,
                    "https://app.auraplay.local/mini.html");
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

        public async void SuspendWebViewAsync()
        {
            _wantSuspended = true;
            try
            {
                await Task.Delay(50);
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
    }
}

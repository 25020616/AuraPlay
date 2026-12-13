using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AuraPlay
{
    internal sealed class RangeFileStream : Stream
    {
        private readonly FileStream _inner;
        private readonly long _start;
        private readonly long _length;
        private long _pos;

        public RangeFileStream(string path, long start, long length)
        {
            _inner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 262144, FileOptions.SequentialScan);
            _start = start;
            _length = length;
            _inner.Seek(start, SeekOrigin.Begin);
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position { get => _pos; set => Seek(value, SeekOrigin.Begin); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long rem = _length - _pos;
            if (rem <= 0) return 0;
            int toRead = (int)Math.Min(count, rem);
            int read = _inner.Read(buffer, offset, toRead);
            _pos += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long next = origin == SeekOrigin.Begin ? offset
                : origin == SeekOrigin.Current ? _pos + offset
                : _length + offset;
            if (next < 0) next = 0;
            if (next > _length) next = _length;
            _pos = next;
            _inner.Seek(_start + _pos, SeekOrigin.Begin);
            return _pos;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class WebViewHostHelper
    {
        private static Task<CoreWebView2Environment> _envTask;

        public static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
        {
            if (_envTask == null)
            {
                var opts = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                _envTask = CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2DataDir, opts);
            }
            return _envTask;
        }

        public static async Task ConfigureWebViewAsync(
            WebView2 webView,
            string uiDir,
            Func<string> getCustomVideoPath,
            EventHandler<CoreWebView2WebMessageReceivedEventArgs> onMessage,
            string startUrl)
        {
            var env = await GetSharedEnvironmentAsync();
            await webView.EnsureCoreWebView2Async(env);

            var core = webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.IsZoomControlEnabled = false;

            core.SetVirtualHostNameToFolderMapping("app.auraplay.local", uiDir, CoreWebView2HostResourceAccessKind.Allow);
            core.SetVirtualHostNameToFolderMapping("cache.auraplay.local", AppPaths.CacheDir, CoreWebView2HostResourceAccessKind.Allow);

            core.AddWebResourceRequestedFilter("https://media.auraplay.local/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, e) => HandleCustomVideoRequest(core, e, getCustomVideoPath);

            if (onMessage != null)
                core.WebMessageReceived += onMessage;

            core.Navigate(startUrl);
        }

        private static void HandleCustomVideoRequest(
            CoreWebView2 core,
            CoreWebView2WebResourceRequestedEventArgs e,
            Func<string> getCustomVideoPath)
        {
            try
            {
                string filePath = getCustomVideoPath?.Invoke();
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    e.Response = core.Environment.CreateWebResourceResponse(Stream.Null, 404, "Not Found", "Access-Control-Allow-Origin: *");
                    return;
                }

                var fi = new FileInfo(filePath);
                long total = fi.Length;
                string ext = fi.Extension.ToLowerInvariant();
                string mime = ext == ".webm" ? "video/webm" : ext == ".mov" ? "video/quicktime" : "video/mp4";

                string rangeHeader = null;
                try { if (e.Request.Headers.Contains("Range")) rangeHeader = e.Request.Headers.GetHeader("Range"); } catch { }

                if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = rangeHeader.Substring(6).Split('-');
                    long start = 0;
                    long.TryParse(parts[0], out start);
                    long end = total - 1;
                    bool openEnded = !(parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]));
                    if (!openEnded)
                        long.TryParse(parts[1], out end);
                    else if (total > 4L * 1024 * 1024)
                        end = Math.Min(total - 1, start + 4L * 1024 * 1024 - 1);
                    if (start < 0) start = 0;
                    if (end >= total) end = total - 1;
                    long len = Math.Max(0, end - start + 1);

                    var stream = new RangeFileStream(filePath, start, len);
                    string headers = "Content-Type: " + mime + "\r\nAccept-Ranges: bytes\r\nContent-Length: " + len
                        + "\r\nContent-Range: bytes " + start + "-" + end + "/" + total
                        + "\r\nCache-Control: private, max-age=3600"
                        + "\r\nAccess-Control-Allow-Origin: *";
                    e.Response = core.Environment.CreateWebResourceResponse(stream, 206, "Partial Content", headers);
                }
                else
                {
                    var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 262144, FileOptions.SequentialScan);
                    string headers = "Content-Type: " + mime + "\r\nAccept-Ranges: bytes\r\nContent-Length: " + total
                        + "\r\nCache-Control: private, max-age=3600"
                        + "\r\nAccess-Control-Allow-Origin: *";
                    e.Response = core.Environment.CreateWebResourceResponse(stream, 200, "OK", headers);
                }
            }
            catch { }
        }
    }
}

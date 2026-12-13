using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AuraPlay
{
    /// <summary>
    /// Zero-Admin, off-UI-thread multithreaded Loopback HTTP/1.1 206 Partial Content media server.
    /// Streams cached SSD 1080p MVs &amp; custom local videos directly to Chromium's hardware video decoder
    /// over 127.0.0.1 with Keep-Alive and 128 KB buffers — ZERO WinForms UI-thread COM marshaling,
    /// ZERO 2 MB chunk re-seek stutters, and per-session random URL token isolation.
    /// </summary>
    internal static class LocalMediaServer
    {
        private static readonly object _sync = new object();
        private static readonly Regex MvKeyRegex = new Regex(@"^mv/([A-Za-z0-9_-]{1,64})\.mp4$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static TcpListener _listener;
        private static volatile bool _running;
        private static int _port;
        private static string _token = "";
        private static Func<string> _getCustomVideoPath;

        public static bool IsRunning => _running && _port > 0;
        public static int Port => _port;

        public static void Start(Func<string> getCustomVideoPath)
        {
            lock (_sync)
            {
                _getCustomVideoPath = getCustomVideoPath;
                if (_running && _listener != null) return;

                byte[] rand = new byte[8];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rand);
                var sb = new StringBuilder(16);
                for (int i = 0; i < rand.Length; i++) sb.Append(rand[i].ToString("x2"));
                _token = sb.ToString();

                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start(32);
                _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _running = true;

                var acceptThread = new Thread(AcceptLoop)
                {
                    IsBackground = true,
                    Name = "AuraPlay-LocalMediaServer"
                };
                acceptThread.Start();
            }
        }

        public static void Stop()
        {
            lock (_sync)
            {
                _running = false;
                try { _listener?.Stop(); } catch { }
                _listener = null;
                _port = 0;
            }
        }

        public static string BuildMvUrl(string trackKey)
        {
            if (string.IsNullOrWhiteSpace(trackKey) || !IsRunning) return "";
            return "http://127.0.0.1:" + _port + "/s/" + _token + "/mv/" + trackKey + ".mp4";
        }

        public static string BuildCustomVideoUrl(long versionTicks)
        {
            if (!IsRunning) return "";
            return "http://127.0.0.1:" + _port + "/s/" + _token + "/custom-video?t=" + versionTicks;
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    var l = _listener;
                    if (l == null) break;
                    client = l.AcceptTcpClient();
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(25);
                    continue;
                }

                var captured = client;
                ThreadPool.QueueUserWorkItem(_ => HandleClient(captured));
            }
        }

        private static string ResolveFilePath(string rawTarget)
        {
            if (string.IsNullOrEmpty(rawTarget)) return null;
            int q = rawTarget.IndexOf('?');
            string path = q >= 0 ? rawTarget.Substring(0, q) : rawTarget;

            string prefix = "/s/" + _token + "/";
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) return null;

            string rel = path.Substring(prefix.Length);
            if (string.Equals(rel, "custom-video", StringComparison.OrdinalIgnoreCase))
            {
                return _getCustomVideoPath?.Invoke();
            }

            var m = MvKeyRegex.Match(rel);
            if (m.Success)
            {
                return Path.Combine(AppPaths.CacheDir, "mv_" + m.Groups[1].Value + ".mp4");
            }
            return null;
        }

        private static void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.NoDelay = true;
                    client.SendBufferSize = 262144;
                    client.ReceiveTimeout = 15000;
                    client.SendTimeout = 15000;

                    using (var net = client.GetStream())
                    {
                        byte[] copyBuf = new byte[131072];

                        // Reuse socket across HTTP/1.1 Keep-Alive requests (zero TCP handshake overhead on seeks/loops!)
                        for (int reqCount = 0; reqCount < 64 && _running; reqCount++)
                        {
                            string requestLine = ReadHeaderLine(net);
                            if (string.IsNullOrEmpty(requestLine)) break;

                            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            while (true)
                            {
                                string line = ReadHeaderLine(net);
                                if (string.IsNullOrEmpty(line)) break;
                                int colon = line.IndexOf(':');
                                if (colon > 0)
                                {
                                    string k = line.Substring(0, colon).Trim();
                                    string v = line.Substring(colon + 1).Trim();
                                    headers[k] = v;
                                }
                            }

                            string[] parts = requestLine.Split(' ');
                            if (parts.Length < 2) break;
                            string method = parts[0].ToUpperInvariant();
                            string target = parts[1];
                            bool keepAlive = !headers.TryGetValue("Connection", out string connVal)
                                || !connVal.Equals("close", StringComparison.OrdinalIgnoreCase);

                            if (method == "OPTIONS")
                            {
                                WriteSimpleResponse(net, 204, "No Content",
                                    "Access-Control-Allow-Origin: *\r\n" +
                                    "Access-Control-Allow-Methods: GET, HEAD, OPTIONS\r\n" +
                                    "Access-Control-Allow-Headers: Range, Content-Type\r\n" +
                                    "Access-Control-Allow-Private-Network: true\r\n" +
                                    "Access-Control-Max-Age: 3600\r\n" +
                                    "Content-Length: 0\r\n", keepAlive);
                                if (!keepAlive) break;
                                continue;
                            }

                            if (method != "GET" && method != "HEAD")
                            {
                                WriteSimpleResponse(net, 405, "Method Not Allowed", "Content-Length: 0\r\n", false);
                                break;
                            }

                            string filePath = ResolveFilePath(target);
                            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                            {
                                WriteSimpleResponse(net, 404, "Not Found",
                                    "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Private-Network: true\r\nContent-Length: 0\r\n", keepAlive);
                                if (!keepAlive) break;
                                continue;
                            }

                            var fi = new FileInfo(filePath);
                            long total = fi.Length;
                            if (total <= 0)
                            {
                                WriteSimpleResponse(net, 404, "Not Found",
                                    "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Private-Network: true\r\nContent-Length: 0\r\n", keepAlive);
                                if (!keepAlive) break;
                                continue;
                            }

                            string ext = fi.Extension.ToLowerInvariant();
                            string mime = ext == ".webm" ? "video/webm" : ext == ".mov" ? "video/quicktime" : "video/mp4";

                            long start = 0;
                            long end = total - 1;
                            bool isRange = false;

                            if (headers.TryGetValue("Range", out string rangeHeader)
                                && !string.IsNullOrEmpty(rangeHeader)
                                && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                            {
                                string spec = rangeHeader.Substring(6).Split(',')[0].Trim();
                                string[] rp = spec.Split('-');
                                bool hasStart = rp.Length > 0 && !string.IsNullOrWhiteSpace(rp[0]);
                                bool hasEnd = rp.Length > 1 && !string.IsNullOrWhiteSpace(rp[1]);

                                if (hasStart && long.TryParse(rp[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out start))
                                {
                                    if (hasEnd && long.TryParse(rp[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedEnd))
                                        end = parsedEnd;
                                    else
                                        end = total - 1;
                                    isRange = true;
                                }
                                else if (!hasStart && hasEnd && long.TryParse(rp[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long suffix) && suffix > 0)
                                {
                                    start = Math.Max(0, total - suffix);
                                    end = total - 1;
                                    isRange = true;
                                }

                                if (isRange && (start < 0 || start >= total))
                                {
                                    WriteSimpleResponse(net, 416, "Range Not Satisfiable",
                                        "Content-Range: bytes */" + total + "\r\n" +
                                        "Access-Control-Allow-Origin: *\r\n" +
                                        "Access-Control-Allow-Private-Network: true\r\n" +
                                        "Content-Length: 0\r\n", keepAlive);
                                    if (!keepAlive) break;
                                    continue;
                                }

                                if (end >= total) end = total - 1;
                                if (end < start) end = start;
                            }

                            long contentLen = end - start + 1;
                            var hdr = new StringBuilder(384);
                            hdr.Append(isRange ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
                            hdr.Append("Content-Type: ").Append(mime).Append("\r\n");
                            hdr.Append("Accept-Ranges: bytes\r\n");
                            hdr.Append("Content-Length: ").Append(contentLen.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                            if (isRange)
                            {
                                hdr.Append("Content-Range: bytes ")
                                   .Append(start.ToString(CultureInfo.InvariantCulture)).Append('-')
                                   .Append(end.ToString(CultureInfo.InvariantCulture)).Append('/')
                                   .Append(total.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                            }
                            hdr.Append("Cache-Control: private, max-age=3600\r\n");
                            hdr.Append("Access-Control-Allow-Origin: *\r\n");
                            hdr.Append("Access-Control-Expose-Headers: Content-Range, Content-Length, Accept-Ranges\r\n");
                            hdr.Append("Access-Control-Allow-Private-Network: true\r\n");
                            hdr.Append("Cross-Origin-Resource-Policy: cross-origin\r\n");
                            hdr.Append(keepAlive ? "Connection: keep-alive\r\n\r\n" : "Connection: close\r\n\r\n");

                            byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr.ToString());
                            net.Write(hdrBytes, 0, hdrBytes.Length);

                            if (method == "GET")
                            {
                                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072, FileOptions.SequentialScan))
                                {
                                    if (start > 0) fs.Seek(start, SeekOrigin.Begin);
                                    long remaining = contentLen;
                                    while (remaining > 0 && _running)
                                    {
                                        int chunk = (int)Math.Min(copyBuf.Length, remaining);
                                        int got = fs.Read(copyBuf, 0, chunk);
                                        if (got <= 0) break;
                                        net.Write(copyBuf, 0, got);
                                        remaining -= got;
                                    }
                                }
                            }

                            net.Flush();
                            if (!keepAlive) break;
                        }
                    }
                }
                catch
                {
                    // Normal when Chromium aborts a range request during track switch / seek
                }
            }
        }

        private static string ReadHeaderLine(Stream stream)
        {
            var sb = new StringBuilder(128);
            int prev = -1;
            while (sb.Length < 4096)
            {
                int b = stream.ReadByte();
                if (b < 0) return sb.Length > 0 ? sb.ToString().TrimEnd('\r') : null;
                if (b == '\n')
                {
                    if (prev == '\r' && sb.Length > 0) sb.Length--;
                    return sb.ToString();
                }
                sb.Append((char)b);
                prev = b;
            }
            return sb.ToString();
        }

        private static void WriteSimpleResponse(Stream net, int code, string reason, string extraHeaders, bool keepAlive)
        {
            string resp = "HTTP/1.1 " + code + " " + reason + "\r\n"
                + extraHeaders
                + (keepAlive ? "Connection: keep-alive\r\n\r\n" : "Connection: close\r\n\r\n");
            byte[] bytes = Encoding.ASCII.GetBytes(resp);
            net.Write(bytes, 0, bytes.Length);
            net.Flush();
        }
    }
}

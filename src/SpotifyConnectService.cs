using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AuraPlay
{
    /// <summary>
    /// Official Spotify Connect Web API client using OAuth 2.0 Authorization Code Flow with PKCE
    /// (zero Client Secret required). Enables 100% silent background track playback on the user's
    /// local Spotify Desktop client with zero window popups or focus stealing.
    /// </summary>
    internal sealed class SpotifyConnectService
    {
        public const string RedirectUri = "http://127.0.0.1:43821/callback";
        private const string Scopes = "user-modify-playback-state user-read-playback-state playlist-read-private playlist-read-collaborative user-library-read";

        private readonly AppSettings _settings;
        private readonly object _tokenLock = new object();
        private CancellationTokenSource _authCts;

        static SpotifyConnectService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
        }

        public SpotifyConnectService(AppSettings settings)
        {
            _settings = settings;
        }

        public bool IsConnected => !string.IsNullOrWhiteSpace(_settings.spotifyClientId)
                                && (!string.IsNullOrWhiteSpace(_settings.spotifyRefreshToken) || !string.IsNullOrWhiteSpace(_settings.spotifyAccessToken));

        public Task<Tuple<bool, string>> ConnectAsync(string clientId)
        {
            return Task.Run(() => ConnectBlocking(clientId));
        }

        public void Disconnect()
        {
            lock (_tokenLock)
            {
                _settings.spotifyAccessToken = "";
                _settings.spotifyRefreshToken = "";
                _settings.spotifyTokenExpiresAtMs = 0;
                _settings.spotifyUserName = "";
                _settings.Save();
            }
        }

        private Tuple<bool, string> ConnectBlocking(string clientId)
        {
            clientId = (clientId ?? "").Trim();
            if (clientId.Length < 16)
                return Tuple.Create(false, "invalid_client_id");

            try { _authCts?.Cancel(); } catch { }
            _authCts = new CancellationTokenSource();
            var ct = _authCts.Token;

            string verifier = GenerateCodeVerifier();
            string challenge = ComputeS256Challenge(verifier);
            string stateToken = Guid.NewGuid().ToString("N");

            using (var listener = new HttpListener())
            {
                try
                {
                    listener.Prefixes.Add("http://127.0.0.1:43821/callback/");
                    listener.Start();
                }
                catch
                {
                    return Tuple.Create(false, "port_busy");
                }

                string authUrl = "https://accounts.spotify.com/authorize"
                    + "?client_id=" + Uri.EscapeDataString(clientId)
                    + "&response_type=code"
                    + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
                    + "&code_challenge_method=S256"
                    + "&code_challenge=" + Uri.EscapeDataString(challenge)
                    + "&state=" + Uri.EscapeDataString(stateToken)
                    + "&scope=" + Uri.EscapeDataString(Scopes);

                try
                {
                    Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });
                }
                catch
                {
                    return Tuple.Create(false, "browser_failed");
                }

                string code = null;
                try
                {
                    var ctxTask = listener.GetContextAsync();
                    if (!ctxTask.Wait(120000, ct))
                        return Tuple.Create(false, "timeout");

                    var ctx = ctxTask.Result;
                    string retState = ctx.Request.QueryString["state"];
                    string err = ctx.Request.QueryString["error"];
                    code = ctx.Request.QueryString["code"];

                    bool okCallback = string.IsNullOrEmpty(err) && !string.IsNullOrEmpty(code) && retState == stateToken;
                    string html = okCallback
                        ? "<!doctype html><html><body style='margin:0;height:100vh;display:grid;place-items:center;background:#09090c;color:#f5f5f7;font-family:Segoe UI,sans-serif'><div style='text-align:center'><h2>AuraPlay Connected</h2><p style='color:#9ca0a8'>Spotify Connect is active. You can close this tab.</p></div></body></html>"
                        : "<!doctype html><html><body style='margin:0;height:100vh;display:grid;place-items:center;background:#09090c;color:#f5f5f7;font-family:Segoe UI,sans-serif'><div style='text-align:center'><h2>Authorization Cancelled</h2><p style='color:#9ca0a8'>You can close this tab and try again in AuraPlay.</p></div></body></html>";

                    byte[] buf = Encoding.UTF8.GetBytes(html);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    ctx.Response.ContentLength64 = buf.Length;
                    ctx.Response.OutputStream.Write(buf, 0, buf.Length);
                    ctx.Response.Close();

                    if (!okCallback) return Tuple.Create(false, err ?? "cancelled");
                }
                catch
                {
                    return Tuple.Create(false, "cancelled");
                }

                // Exchange authorization code for PKCE access & refresh tokens
                string body = "client_id=" + Uri.EscapeDataString(clientId)
                    + "&grant_type=authorization_code"
                    + "&code=" + Uri.EscapeDataString(code)
                    + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
                    + "&code_verifier=" + Uri.EscapeDataString(verifier);

                int status;
                string resp = HttpRequest("POST", "https://accounts.spotify.com/api/token", null, body, "application/x-www-form-urlencoded", out status);
                if (status < 200 || status >= 300 || string.IsNullOrEmpty(resp))
                    return Tuple.Create(false, "token_failed");

                var dict = JsonUtil.DeserializeDict(resp);
                string access = dict.ContainsKey("access_token") ? Convert.ToString(dict["access_token"]) : "";
                string refresh = dict.ContainsKey("refresh_token") ? Convert.ToString(dict["refresh_token"]) : "";
                int expiresIn = dict.ContainsKey("expires_in") ? Convert.ToInt32(dict["expires_in"]) : 3600;
                if (string.IsNullOrWhiteSpace(access))
                    return Tuple.Create(false, "token_empty");

                string displayName = "Spotify";
                try
                {
                    int meStatus;
                    string meJson = HttpRequest("GET", "https://api.spotify.com/v1/me", access, null, null, out meStatus);
                    if (meStatus == 200 && !string.IsNullOrEmpty(meJson))
                    {
                        var me = JsonUtil.DeserializeDict(meJson);
                        if (me.ContainsKey("display_name") && !string.IsNullOrWhiteSpace(Convert.ToString(me["display_name"])))
                            displayName = Convert.ToString(me["display_name"]);
                    }
                }
                catch { }

                lock (_tokenLock)
                {
                    _settings.spotifyClientId = clientId;
                    _settings.spotifyAccessToken = access;
                    if (!string.IsNullOrWhiteSpace(refresh)) _settings.spotifyRefreshToken = refresh;
                    _settings.spotifyTokenExpiresAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + expiresIn * 1000L;
                    _settings.spotifyUserName = displayName;
                    _settings.Save();
                }

                return Tuple.Create(true, displayName);
            }
        }

        private string EnsureAccessToken()
        {
            lock (_tokenLock)
            {
                if (string.IsNullOrWhiteSpace(_settings.spotifyClientId)) return null;
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (!string.IsNullOrWhiteSpace(_settings.spotifyAccessToken) && nowMs < _settings.spotifyTokenExpiresAtMs - 60000)
                    return _settings.spotifyAccessToken;

                if (string.IsNullOrWhiteSpace(_settings.spotifyRefreshToken))
                    return null;

                string body = "client_id=" + Uri.EscapeDataString(_settings.spotifyClientId)
                    + "&grant_type=refresh_token"
                    + "&refresh_token=" + Uri.EscapeDataString(_settings.spotifyRefreshToken);

                int status;
                string resp = HttpRequest("POST", "https://accounts.spotify.com/api/token", null, body, "application/x-www-form-urlencoded", out status);
                if (status < 200 || status >= 300 || string.IsNullOrEmpty(resp))
                    return null;

                var dict = JsonUtil.DeserializeDict(resp);
                string access = dict.ContainsKey("access_token") ? Convert.ToString(dict["access_token"]) : "";
                if (string.IsNullOrWhiteSpace(access)) return null;

                string refresh = dict.ContainsKey("refresh_token") ? Convert.ToString(dict["refresh_token"]) : "";
                int expiresIn = dict.ContainsKey("expires_in") ? Convert.ToInt32(dict["expires_in"]) : 3600;

                _settings.spotifyAccessToken = access;
                if (!string.IsNullOrWhiteSpace(refresh)) _settings.spotifyRefreshToken = refresh;
                _settings.spotifyTokenExpiresAtMs = nowMs + expiresIn * 1000L;
                _settings.Save();
                return access;
            }
        }

        /// <summary>
        /// Plays ANY song directly on the user's running Windows Spotify Desktop client via Spotify Connect
        /// with ZERO windows opening and ZERO focus loss.
        /// </summary>
        public bool TryPlayTrackSilently(string title, string artist, string knownUri, out string resolvedUri, out string errorCode)
        {
            resolvedUri = knownUri ?? "";
            errorCode = "";

            string token = EnsureAccessToken();
            if (string.IsNullOrWhiteSpace(token))
            {
                errorCode = "not_connected";
                return false;
            }

            try
            {
                // 1. Resolve exact Spotify Track URI if not cached yet
                if (string.IsNullOrWhiteSpace(resolvedUri) || !resolvedUri.StartsWith("spotify:track:", StringComparison.OrdinalIgnoreCase))
                {
                    resolvedUri = SearchTrackUri(token, title, artist);
                    if (string.IsNullOrWhiteSpace(resolvedUri))
                    {
                        errorCode = "track_not_found";
                        return false;
                    }
                }

                // 2. Locate user's active or Computer (Windows Desktop) Spotify Connect device
                string deviceId = FindDesktopDeviceId(token);

                // 3. Fire silent Spotify Connect play command
                string url = "https://api.spotify.com/v1/me/player/play"
                    + (!string.IsNullOrEmpty(deviceId) ? ("?device_id=" + Uri.EscapeDataString(deviceId)) : "");
                string payload = JsonUtil.Serialize(new { uris = new[] { resolvedUri } });

                int status;
                string resp = HttpRequest("PUT", url, token, payload, "application/json", out status);

                if (status >= 200 && status < 300)
                    return true;

                if (status == 403 && resp != null && resp.IndexOf("PREMIUM_REQUIRED", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    errorCode = "premium_required";
                    return false;
                }
                if (status == 404)
                {
                    errorCode = "no_device";
                    return false;
                }
                errorCode = "api_" + status;
                return false;
            }
            catch
            {
                errorCode = "network_error";
                return false;
            }
        }

        private string SearchTrackUri(string token, string title, string artist)
        {
            string q = string.IsNullOrWhiteSpace(artist) ? title : (title + " " + artist);
            string url = "https://api.spotify.com/v1/search?q=" + Uri.EscapeDataString(q.Trim()) + "&type=track&limit=6";
            int status;
            string json = HttpRequest("GET", url, token, null, null, out status);
            if (status != 200 || string.IsNullOrEmpty(json)) return "";

            var root = JsonUtil.DeserializeDict(json);
            var tracksObj = root.ContainsKey("tracks") ? root["tracks"] as Dictionary<string, object> : null;
            var items = tracksObj != null && tracksObj.ContainsKey("items") ? tracksObj["items"] as ArrayList : null;
            if (items == null || items.Count == 0) return "";

            string bestUri = "";
            int bestScore = -1;
            foreach (object obj in items)
            {
                var item = obj as Dictionary<string, object>;
                if (item == null) continue;
                string uri = item.ContainsKey("uri") ? Convert.ToString(item["uri"]) : "";
                string nm = item.ContainsKey("name") ? Convert.ToString(item["name"]) : "";
                if (string.IsNullOrWhiteSpace(uri)) continue;

                string artStr = "";
                var arts = item.ContainsKey("artists") ? item["artists"] as ArrayList : null;
                if (arts != null)
                {
                    var names = new List<string>();
                    foreach (object ao in arts)
                    {
                        var ad = ao as Dictionary<string, object>;
                        if (ad != null && ad.ContainsKey("name")) names.Add(Convert.ToString(ad["name"]));
                    }
                    artStr = string.Join(", ", names);
                }

                int score = SpotifyBridge.IsSameTrack(nm, artStr, title, artist) ? 100 : 20;
                if (string.Equals(nm.Trim(), (title ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) score += 30;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestUri = uri;
                }
            }
            return bestUri;
        }

        private string FindDesktopDeviceId(string token)
        {
            int status;
            string json = HttpRequest("GET", "https://api.spotify.com/v1/me/player/devices", token, null, null, out status);
            if (status != 200 || string.IsNullOrEmpty(json)) return "";

            var root = JsonUtil.DeserializeDict(json);
            var devs = root.ContainsKey("devices") ? root["devices"] as ArrayList : null;
            if (devs == null || devs.Count == 0) return "";

            string computerId = "";
            string activeId = "";
            string firstId = "";

            foreach (object obj in devs)
            {
                var d = obj as Dictionary<string, object>;
                if (d == null) continue;
                string id = d.ContainsKey("id") ? Convert.ToString(d["id"]) : "";
                string type = d.ContainsKey("type") ? Convert.ToString(d["type"]) : "";
                bool isActive = d.ContainsKey("is_active") && d["is_active"] != null && Convert.ToBoolean(d["is_active"]);
                if (string.IsNullOrEmpty(id)) continue;

                if (string.IsNullOrEmpty(firstId)) firstId = id;
                if (isActive && string.Equals(type, "Computer", StringComparison.OrdinalIgnoreCase)) return id;
                if (string.Equals(type, "Computer", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(computerId)) computerId = id;
                if (isActive && string.IsNullOrEmpty(activeId)) activeId = id;
            }

            if (!string.IsNullOrEmpty(computerId)) return computerId;
            if (!string.IsNullOrEmpty(activeId)) return activeId;
            return firstId;
        }

        private int _cachedConnectVol = -1;
        private long _lastConnectVolPollMs;

        public bool TryGetVolume(out int volumePercent)
        {
            volumePercent = 100;
            if (!IsConnected) return false;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_cachedConnectVol >= 0 && (now - _lastConnectVolPollMs) < 2500)
            {
                volumePercent = _cachedConnectVol;
                return true;
            }
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return false;
                int status;
                string json = HttpRequest("GET", "https://api.spotify.com/v1/me/player", token, null, null, out status);
                _lastConnectVolPollMs = now;
                if (status != 200 || string.IsNullOrEmpty(json)) return false;
                var root = JsonUtil.DeserializeDict(json);
                var dev = root.ContainsKey("device") ? root["device"] as Dictionary<string, object> : null;
                if (dev != null && dev.ContainsKey("volume_percent") && dev["volume_percent"] != null)
                {
                    int v = Math.Max(0, Math.Min(100, Convert.ToInt32(dev["volume_percent"])));
                    _cachedConnectVol = v;
                    volumePercent = v;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public bool TrySetVolume(int volumePercent)
        {
            if (!IsConnected) return false;
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return false;
                int v = Math.Max(0, Math.Min(100, volumePercent));
                int status;
                HttpRequest("PUT", "https://api.spotify.com/v1/me/player/volume?volume_percent=" + v, token, null, null, out status);
                if (status == 204 || status == 200)
                {
                    _cachedConnectVol = v;
                    _lastConnectVolPollMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    return true;
                }
                return false;
            }
            catch { return false; }
        }

        public bool TrySeek(long positionMs)
        {
            if (!IsConnected) return false;
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return false;
                long pos = Math.Max(0, positionMs);
                int status;
                HttpRequest("PUT", "https://api.spotify.com/v1/me/player/seek?position_ms=" + pos, token, null, null, out status);
                if (status == 204 || status == 200 || status == 202) return true;
                if (status == 404)
                {
                    string devId = FindDesktopDeviceId(token);
                    if (!string.IsNullOrEmpty(devId))
                    {
                        HttpRequest("PUT", "https://api.spotify.com/v1/me/player/seek?position_ms=" + pos + "&device_id=" + Uri.EscapeDataString(devId), token, null, null, out status);
                        return status == 204 || status == 200 || status == 202;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        public bool TryNextTrack()
        {
            return TryPostPlayerAction("https://api.spotify.com/v1/me/player/next");
        }

        public bool TryPreviousTrack()
        {
            return TryPostPlayerAction("https://api.spotify.com/v1/me/player/previous");
        }

        private bool TryPostPlayerAction(string endpoint)
        {
            if (!IsConnected) return false;
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return false;
                int status;
                HttpRequest("POST", endpoint, token, null, null, out status);
                if (status == 204 || status == 200 || status == 202) return true;
                if (status == 404)
                {
                    string devId = FindDesktopDeviceId(token);
                    if (!string.IsNullOrEmpty(devId))
                    {
                        HttpRequest("POST", endpoint + "?device_id=" + Uri.EscapeDataString(devId), token, null, null, out status);
                        return status == 204 || status == 200 || status == 202;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        public List<SearchPlaylistDto> GetUserPlaylists()
        {
            var list = new List<SearchPlaylistDto>();
            if (!IsConnected) return list;
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return list;

                // Always include user's Liked Songs at top when connected!
                list.Add(new SearchPlaylistDto
                {
                    id = "liked_songs",
                    title = "Liked Songs",
                    creator = _settings.spotifyUserName ?? "Spotify",
                    artworkUrl = "",
                    trackCount = 0,
                    source = "spotify",
                    spotifyUri = "spotify:collection:tracks"
                });

                int status;
                string json = HttpRequest("GET", "https://api.spotify.com/v1/me/playlists?limit=30", token, null, null, out status);
                if (status != 200 || string.IsNullOrEmpty(json)) return list;

                var root = JsonUtil.DeserializeDict(json);
                var items = root.ContainsKey("items") ? root["items"] as ArrayList : null;
                if (items == null) return list;

                foreach (object obj in items)
                {
                    var it = obj as Dictionary<string, object>;
                    if (it == null) continue;
                    string id = it.ContainsKey("id") ? Convert.ToString(it["id"]) : "";
                    string name = it.ContainsKey("name") ? Convert.ToString(it["name"]) : "";
                    string uri = it.ContainsKey("uri") ? Convert.ToString(it["uri"]) : "";
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) continue;

                    var owner = it.ContainsKey("owner") ? it["owner"] as Dictionary<string, object> : null;
                    string creator = owner != null && owner.ContainsKey("display_name") ? Convert.ToString(owner["display_name"]) : "Spotify";
                    var tracksObj = it.ContainsKey("tracks") ? it["tracks"] as Dictionary<string, object> : null;
                    int total = tracksObj != null && tracksObj.ContainsKey("total") && tracksObj["total"] != null ? Convert.ToInt32(tracksObj["total"]) : 0;

                    string art = "";
                    var imgs = it.ContainsKey("images") ? it["images"] as ArrayList : null;
                    if (imgs != null && imgs.Count > 0)
                    {
                        var img0 = imgs[0] as Dictionary<string, object>;
                        if (img0 != null && img0.ContainsKey("url")) art = Convert.ToString(img0["url"]);
                    }

                    list.Add(new SearchPlaylistDto
                    {
                        id = id,
                        title = name,
                        creator = creator,
                        artworkUrl = art,
                        trackCount = total,
                        source = "spotify",
                        spotifyUri = uri
                    });
                }
            }
            catch { }
            return list;
        }

        public PlaylistDetailDto GetSpotifyPlaylistDetail(string playlistId, string fallbackTitle, string fallbackCreator, string fallbackArt, string spotifyUri)
        {
            var detail = new PlaylistDetailDto
            {
                id = playlistId ?? "",
                title = fallbackTitle ?? "Spotify Playlist",
                creator = fallbackCreator ?? "Spotify",
                artworkUrl = fallbackArt ?? "",
                source = "spotify",
                spotifyUri = spotifyUri ?? ""
            };
            if (!IsConnected || string.IsNullOrWhiteSpace(playlistId)) return detail;

            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) return detail;

                string url = playlistId == "liked_songs"
                    ? "https://api.spotify.com/v1/me/tracks?limit=40"
                    : "https://api.spotify.com/v1/playlists/" + Uri.EscapeDataString(playlistId) + "/tracks?limit=40";
                int status;
                string json = HttpRequest("GET", url, token, null, null, out status);
                if (status != 200 || string.IsNullOrEmpty(json)) return detail;

                var root = JsonUtil.DeserializeDict(json);
                var items = root.ContainsKey("items") ? root["items"] as ArrayList : null;
                if (items == null) return detail;

                foreach (object obj in items)
                {
                    var row = obj as Dictionary<string, object>;
                    var tr = row != null && row.ContainsKey("track") ? row["track"] as Dictionary<string, object> : null;
                    if (tr == null) continue;

                    string tTitle = tr.ContainsKey("name") ? Convert.ToString(tr["name"]) : "";
                    string tUri = tr.ContainsKey("uri") ? Convert.ToString(tr["uri"]) : "";
                    if (string.IsNullOrWhiteSpace(tTitle)) continue;

                    long durMs = tr.ContainsKey("duration_ms") && tr["duration_ms"] != null ? Convert.ToInt64(tr["duration_ms"]) : 0;
                    var arts = tr.ContainsKey("artists") ? tr["artists"] as ArrayList : null;
                    var names = new List<string>();
                    if (arts != null)
                    {
                        foreach (object ao in arts)
                        {
                            var ad = ao as Dictionary<string, object>;
                            if (ad != null && ad.ContainsKey("name")) names.Add(Convert.ToString(ad["name"]));
                        }
                    }
                    string tArtist = string.Join(", ", names);

                    var album = tr.ContainsKey("album") ? tr["album"] as Dictionary<string, object> : null;
                    string tAlbum = album != null && album.ContainsKey("name") ? Convert.ToString(album["name"]) : "";
                    string art = fallbackArt ?? "";
                    var imgs = album != null && album.ContainsKey("images") ? album["images"] as ArrayList : null;
                    if (imgs != null && imgs.Count > 0)
                    {
                        var img0 = imgs[0] as Dictionary<string, object>;
                        if (img0 != null && img0.ContainsKey("url")) art = Convert.ToString(img0["url"]);
                    }

                    detail.tracks.Add(new SearchTrackDto
                    {
                        id = tr.ContainsKey("id") ? Convert.ToString(tr["id"]) : Guid.NewGuid().ToString("N"),
                        title = tTitle,
                        artist = tArtist,
                        album = tAlbum,
                        artworkUrl = art,
                        spotifyUri = tUri,
                        durationMs = durMs,
                        spotifyQuery = (tTitle + " " + tArtist).Trim()
                    });
                }
            }
            catch { }
            return detail;
        }

        public bool TryPlayContextSilently(string contextUri, string offsetTrackUri, out string errorCode)
        {
            errorCode = "";
            if (!IsConnected || string.IsNullOrWhiteSpace(contextUri)) { errorCode = "not_connected"; return false; }
            try
            {
                string token = EnsureAccessToken();
                if (string.IsNullOrEmpty(token)) { errorCode = "not_connected"; return false; }

                string deviceId = FindDesktopDeviceId(token);
                string url = "https://api.spotify.com/v1/me/player/play"
                    + (string.IsNullOrEmpty(deviceId) ? "" : ("?device_id=" + Uri.EscapeDataString(deviceId)));

                string body = !string.IsNullOrWhiteSpace(offsetTrackUri)
                    ? JsonUtil.Serialize(new { context_uri = contextUri, offset = new { uri = offsetTrackUri } })
                    : JsonUtil.Serialize(new { context_uri = contextUri });

                int status;
                HttpRequest("PUT", url, token, body, "application/json", out status);
                if (status == 204 || status == 200 || status == 202) return true;
                if (status == 403) errorCode = "premium_required";
                else if (status == 404) errorCode = "no_device";
                else errorCode = "api_" + status;
                return false;
            }
            catch
            {
                errorCode = "network";
                return false;
            }
        }

        private static string HttpRequest(string method, string url, string bearerToken, string body, string contentType, out int statusCode)
        {
            statusCode = 0;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.UserAgent = "AuraPlay/1.0";
                if (!string.IsNullOrWhiteSpace(bearerToken))
                    req.Headers["Authorization"] = "Bearer " + bearerToken;

                if (body != null)
                {
                    byte[] data = Encoding.UTF8.GetBytes(body);
                    req.ContentType = contentType ?? "application/json";
                    req.ContentLength = data.Length;
                    using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                }
                else if (method == "PUT" || method == "POST")
                {
                    req.ContentLength = 0;
                }

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    statusCode = (int)resp.StatusCode;
                    using (var rs = resp.GetResponseStream())
                    using (var sr = new StreamReader(rs, Encoding.UTF8))
                        return sr.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                var errResp = ex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    statusCode = (int)errResp.StatusCode;
                    try
                    {
                        using (var rs = errResp.GetResponseStream())
                        using (var sr = new StreamReader(rs, Encoding.UTF8))
                            return sr.ReadToEnd();
                    }
                    catch { }
                }
                return "";
            }
        }

        private static string GenerateCodeVerifier()
        {
            byte[] bytes = new byte[48];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Base64Url(bytes);
        }

        private static string ComputeS256Challenge(string verifier)
        {
            using (var sha = SHA256.Create())
            {
                return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            }
        }

        private static string Base64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}

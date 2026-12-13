using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AuraPlay
{
    internal sealed class TrackEnrichmentResult
    {
        public string trackKey { get; set; } = "";
        public long cachedDurationMs { get; set; }
        public string lyricsStatus { get; set; } = "none";
        public bool wordSynced { get; set; }
        public string lyricsSource { get; set; } = "";
        public List<LyricLineDto> lyrics { get; set; } = new List<LyricLineDto>();
        public string plainLyrics { get; set; } = "";
        public string musicVideoUrl { get; set; } = "";
        public string highResArtworkUrl { get; set; } = "";
    }

    /// <summary>
    /// Handles zero-auth synced lyrics (LRCLIB), official 1080p music video backdrop matching (iTunes Search),
    /// and live Spotlight search (iTunes + Deezer) with local caching.
    /// </summary>
    internal sealed class MetadataService
    {
        private static readonly Regex LrcTagRegex = new Regex(@"\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex CleanJunkRegex = new Regex(@"\s*[\(\[](?:feat\.?|ft\.?|slowed|reverb|sped\s*up|speed\s*up|nightcore|daycore|mashup|official|audio|video|remaster(?:ed)?|club|remix|rmx|remake|rework|bootleg|flip|drill|vinahouse|softer|soft|acoustic|unplugged|orchestral|lofi|lo-fi|explicit|live|radio\s*edit|extended|vip|version)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DashSuffixRegex = new Regex(@"\s+-\s+(?:remaster(?:ed)?|slowed|sped\s*up|speed\s*up|nightcore|daycore|mashup|club|remix|rmx|remake|rework|bootleg|flip|drill|vinahouse|softer|soft|acoustic|unplugged|orchestral|lofi|lo-fi|live|single|radio|edit|extended|vip|from\s+).*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CleanNoiseOnlyRegex = new Regex(@"\s*[\(\[](?:feat\.?|ft\.?|official\s*(?:audio|video|mv|lyric)?|remaster(?:ed)?|explicit|hd|4k)[^\)\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TempoVariantRegex = new Regex(@"\b(slowed|sped\s*up|speed\s*up|reverb|nightcore|daycore)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static MetadataService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            ServicePointManager.DefaultConnectionLimit = 12;
        }

        private static string HttpGet(string url, int timeoutMs = 6000, string referer = null)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "AuraPlay/1.0 (https://giahuydevtrai.online)";
            if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var sr = new StreamReader(stream, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            string s = CleanJunkRegex.Replace(title, "");
            s = DashSuffixRegex.Replace(s, "");
            return s.Trim();
        }

        private static string CleanTitlePreserveArrangement(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            return CleanNoiseOnlyRegex.Replace(title, "").Trim();
        }

        private static readonly string[] ArtistSeparators = { ",", ";", "\u3001", "/", " & ", " feat.", " ft.", " feat ", " ft ", " x ", " X " };

        private static string CleanArtist(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return "";
            string a = artist.Trim();
            int cut = a.Length;
            foreach (string sep in ArtistSeparators)
            {
                int idx = a.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
                if (idx > 0 && idx < cut) cut = idx;
            }
            return a.Substring(0, cut).Trim();
        }

        private static bool ArtistListMatches(string candArtist, string expectedPrimaryArtist)
        {
            string na = Norm(expectedPrimaryArtist);
            if (string.IsNullOrEmpty(na) || string.IsNullOrWhiteSpace(candArtist)) return false;

            string fullNorm = Norm(candArtist);
            if (fullNorm == na) return true;

            string[] parts = candArtist.Split(ArtistSeparators, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                string np = Norm(p);
                if (string.IsNullOrEmpty(np)) continue;
                if (np == na) return true;
                if (na.Length >= 3 && np.Length >= 3 && (np.Contains(na) || na.Contains(np))) return true;
            }
            return TokenOverlap(candArtist, expectedPrimaryArtist) >= 0.55;
        }

        private static string FoldDiacritics(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string formD = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(formD.Length);
            foreach (char ch in formD)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                    continue;
                if (ch == '\u0111' || ch == '\u0110') sb.Append('d');      // đ / Đ
                else if (ch == '\u00F8' || ch == '\u00D8') sb.Append('o'); // ø / Ø
                else if (ch == '\u0142' || ch == '\u0141') sb.Append('l'); // ł / Ł
                else sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string folded = FoldDiacritics(s);
            var sb = new StringBuilder(folded.Length);
            foreach (char ch in folded)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static HashSet<string> Tokenize(string s)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(s)) return set;
            string folded = FoldDiacritics(s);
            var cur = new StringBuilder();
            foreach (char ch in folded)
            {
                if (char.IsLetterOrDigit(ch)) cur.Append(ch);
                else if (cur.Length > 0) { set.Add(cur.ToString()); cur.Clear(); }
            }
            if (cur.Length > 0) set.Add(cur.ToString());
            return set;
        }

        private static readonly string[][] ArrangementVariantGroups =
        {
            new[] { "remix", "rmx", "vinahouse" },
            new[] { "remake", "rework" },
            new[] { "bootleg", "flip" },
            new[] { "club" },
            new[] { "drill" },
            new[] { "mashup" },
            new[] { "lofi", "lo-fi" },
            new[] { "acoustic", "unplugged" },
            new[] { "live" },
            new[] { "piano" },
            new[] { "softer", "soft" },
            new[] { "orchestral", "orchestra", "symphonic" },
            new[] { "vip" },
            new[] { "extended" },
            new[] { "cover" },
            new[] { "demo" },
            new[] { "interlude", "intro", "outro", "skit" },
            new[] { "instrumental" },
            new[] { "karaoke" }
        };

        private static readonly string[] TempoVariantTags = { "slowed", "sped up", "speed up", "nightcore", "daycore" };

        private static bool ContainsWordTag(string foldedLower, string tag)
        {
            return Regex.IsMatch(foldedLower, @"(?:^|[^a-z0-9])" + Regex.Escape(tag) + @"(?:$|[^a-z0-9])");
        }

        internal static bool IsArrangementVariantTitle(string title)
        {
            string low = FoldDiacritics(title ?? "");
            foreach (var grp in ArrangementVariantGroups)
            {
                foreach (string tag in grp)
                {
                    if (ContainsWordTag(low, tag)) return true;
                }
            }
            return false;
        }

        internal static bool HasMismatchedVariantTag(string candTitle, string expectedTitle, bool allowTempoStretch = false)
        {
            string cLow = FoldDiacritics(candTitle ?? "");
            string eLow = FoldDiacritics(expectedTitle ?? "");

            // STRICT SYMMETRIC ARRANGEMENT SHIELD:
            // - Original songs NEVER match Remix/Live/Acoustic/Drill/Softer/Lo-Fi/Cover uploads!
            // - Remix/Live/Acoustic/Drill/Softer songs NEVER steal Original song timestamps!
            foreach (var grp in ArrangementVariantGroups)
            {
                bool candHas = false, expHas = false;
                foreach (string tag in grp)
                {
                    if (!candHas && ContainsWordTag(cLow, tag)) candHas = true;
                    if (!expHas && ContainsWordTag(eLow, tag)) expHas = true;
                }
                if (candHas != expHas) return true;
            }

            if (!allowTempoStretch)
            {
                foreach (string tag in TempoVariantTags)
                {
                    bool candHas = ContainsWordTag(cLow, tag);
                    bool expHas = ContainsWordTag(eLow, tag);
                    if (candHas != expHas) return true;
                }
            }
            return false;
        }

        private static double TokenOverlap(string a, string b)
        {
            var sa = Tokenize(a);
            var sb = Tokenize(b);
            if (sa.Count == 0 || sb.Count == 0) return 0;
            int inter = 0;
            foreach (var tok in sa) if (sb.Contains(tok)) inter++;
            return (double)inter / Math.Max(sa.Count, sb.Count);
        }

        public static void PurgeStaleCaches()
        {
            try
            {
                foreach (string f in Directory.GetFiles(AppPaths.CacheDir, "meta_*.json"))
                {
                    string name = Path.GetFileName(f);
                    if (!name.StartsWith("meta_v14_", StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
                // Clean up any interrupted partial MV downloads from previous runs & cap cached MVs to 4 files
                foreach (string p in Directory.GetFiles(AppPaths.CacheDir, "mv_*.part"))
                {
                    try { File.Delete(p); } catch { }
                }
                PruneMusicVideoCache(4);
            }
            catch { }
        }

        private static readonly object _mvCacheLock = new object();

        public static string GetCachedMusicVideoUrlIfReady(string trackKey)
        {
            if (string.IsNullOrWhiteSpace(trackKey)) return "";
            try
            {
                string path = Path.Combine(AppPaths.CacheDir, "mv_" + trackKey + ".mp4");
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 100 * 1024)
                {
                    try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch { }
                    return LocalMediaServer.BuildMvUrl(trackKey);
                }
            }
            catch { }
            return "";
        }

        public static string EnsureMusicVideoCached(string trackKey, string remoteUrl, Func<bool> shouldContinue)
        {
            if (string.IsNullOrWhiteSpace(trackKey) || string.IsNullOrWhiteSpace(remoteUrl)) return "";
            string ready = GetCachedMusicVideoUrlIfReady(trackKey);
            if (!string.IsNullOrEmpty(ready)) return ready;
            if (!remoteUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !remoteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return "";

            string finalPath = Path.Combine(AppPaths.CacheDir, "mv_" + trackKey + ".mp4");
            string partPath = Path.Combine(AppPaths.CacheDir, "mv_" + trackKey + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".part");
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(remoteUrl);
                req.Method = "GET";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 16000;
                req.UserAgent = "AuraPlay/1.0 (https://giahuydevtrai.online)";

                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var src = resp.GetResponseStream())
                {
                    if (src == null) return "";
                    if (resp.ContentLength > 42L * 1024 * 1024) return "";

                    long written = 0;
                    byte[] buf = new byte[131072];
                    using (var dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072))
                    {
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (shouldContinue != null && !shouldContinue())
                                return "";
                            written += n;
                            if (written > 42L * 1024 * 1024)
                                return "";
                            dst.Write(buf, 0, n);
                        }
                    }

                    if (written < 100 * 1024) return "";
                }

                lock (_mvCacheLock)
                {
                    if (File.Exists(finalPath))
                    {
                        try { File.Delete(partPath); } catch { }
                    }
                    else
                    {
                        File.Move(partPath, finalPath);
                    }
                    PruneMusicVideoCache(4);
                }

                return LocalMediaServer.BuildMvUrl(trackKey);
            }
            catch
            {
                return "";
            }
            finally
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            }
        }

        private static void PruneMusicVideoCache(int maxFiles)
        {
            try
            {
                var files = Directory.GetFiles(AppPaths.CacheDir, "mv_*.mp4")
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToList();
                for (int i = maxFiles; i < files.Count; i++)
                {
                    try { files[i].Delete(); } catch { }
                }
            }
            catch { }
        }

        public Task<TrackEnrichmentResult> EnrichTrackAsync(string trackKey, string title, string artist, string album, long durationMs, bool forceRefresh = false)
        {
            return Task.Run(() => EnrichTrack(trackKey, title, artist, album, durationMs, forceRefresh));
        }

        public TrackEnrichmentResult EnrichTrack(string trackKey, string title, string artist, string album, long durationMs, bool forceRefresh = false)
        {
            var res = new TrackEnrichmentResult { trackKey = trackKey, cachedDurationMs = durationMs };
            if (string.IsNullOrWhiteSpace(title)) return res;

            string cacheFile = Path.Combine(AppPaths.CacheDir, "meta_v14_" + trackKey + ".json");
            if (!forceRefresh)
            {
                try
                {
                    if (File.Exists(cacheFile))
                    {
                        var cached = JsonUtil.Deserialize<TrackEnrichmentResult>(File.ReadAllText(cacheFile));
                        if (cached != null)
                        {
                            // Invalidate if cached with a stale/different track duration (e.g. SMTC race on track switch!)
                            bool durMismatch = durationMs > 5000 && cached.cachedDurationMs > 5000
                                && Math.Abs(cached.cachedDurationMs - durationMs) > 8000;
                            // Re-check "none" tracks automatically after 6 hours so newly indexed songs pick up lyrics!
                            bool expiredNone = string.Equals(cached.lyricsStatus, "none", StringComparison.OrdinalIgnoreCase)
                                && (DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile)).TotalHours > 6;
                            if (!durMismatch && !expiredNone) return cached;
                        }
                    }
                }
                catch { }
            }

            // Fetch Lyrics (Real Word-Sync TTML/YRC + Line-LRC waterfall) and Music Video in parallel
            var lyricsTask = Task.Run(() => FetchLyrics(title, artist, album, durationMs));
            var mvTask = Task.Run(() => FetchMusicVideoAndArt(title, artist));
            Task.WaitAll(new Task[] { lyricsTask, mvTask }, 9500);

            if (lyricsTask.IsCompleted && lyricsTask.Result != null)
            {
                res.lyricsStatus = lyricsTask.Result.Item1;
                res.lyrics = lyricsTask.Result.Item2;
                res.plainLyrics = lyricsTask.Result.Item3;
                res.wordSynced = lyricsTask.Result.Item4;
                res.lyricsSource = lyricsTask.Result.Item5 ?? "";
            }

            if (mvTask.IsCompleted && mvTask.Result != null)
            {
                res.musicVideoUrl = mvTask.Result.Item1 ?? "";
                res.highResArtworkUrl = mvTask.Result.Item2 ?? "";
            }

            try
            {
                File.WriteAllText(cacheFile, JsonUtil.Serialize(res));
            }
            catch { }

            return res;
        }

        private static bool HasRealWordTimestamps(List<LyricLineDto> lines)
        {
            if (lines == null || lines.Count < 4) return false;
            int withWords = 0;
            var durBuckets = new Dictionary<long, int>();
            int totalWords = 0;
            int maxSameDur = 0;
            int absurdWordCount = 0;
            int absurdLineCount = 0;

            foreach (var ln in lines)
            {
                if (ln.endMs > ln.timeMs && (ln.endMs - ln.timeMs) > 22000)
                    absurdLineCount++;

                if (ln.words != null && ln.words.Count >= 2)
                {
                    withWords++;
                    foreach (var w in ln.words)
                    {
                        long d = Math.Max(0, w.endMs - w.startMs);
                        bool isPunctOnly = !string.IsNullOrEmpty(w.text) && w.text.All(ch => !char.IsLetterOrDigit(ch));
                        if (d > 6000 || (isPunctOnly && d > 1500))
                            absurdWordCount++;
                        if (d < 15) continue;
                        long bucket = d / 25;
                        int cnt = (durBuckets.ContainsKey(bucket) ? durBuckets[bucket] : 0) + 1;
                        durBuckets[bucket] = cnt;
                        if (cnt > maxSameDur) maxSameDur = cnt;
                        totalWords++;
                    }
                }
            }
            if (withWords < Math.Min(4, Math.Max(2, lines.Count / 3))) return false;
            // Reject uniform fake-word stubs (e.g. every word hard-coded to identical 390ms duration)
            if (totalWords >= 12 && durBuckets.Count <= 2 && maxSameDur > totalWords * 0.85) return false;
            // Reject mangled auto-aligned files (e.g. 30s single line or 6s+ commas/pronouns)
            if (absurdLineCount > Math.Max(1, lines.Count / 8)) return false;
            if (totalWords >= 8 && absurdWordCount > Math.Max(2, totalWords / 12)) return false;
            if (HasGarbledSpacing(lines)) return false;
            return true;
        }

        /// <summary>
        /// Rejects broken KRC/YRC uploads where syllables were split with stray spaces mid-word
        /// (e.g. "Em là ai từ đâ u bướ c đế n nơ i đâ y") so clean lyrics are displayed instead!
        /// </summary>
        private static bool HasGarbledSpacing(List<LyricLineDto> lines)
        {
            if (lines == null || lines.Count < 4) return false;
            int totalLatinToks = 0;
            int straySingleLetters = 0;
            foreach (var ln in lines)
            {
                if (string.IsNullOrWhiteSpace(ln.text)) continue;
                string[] toks = ln.text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in toks)
                {
                    var core = new StringBuilder(raw.Length);
                    bool hasCjk = false;
                    foreach (char ch in raw)
                    {
                        if (IsCjkChar(ch)) { hasCjk = true; break; }
                        if (char.IsLetter(ch)) core.Append(ch);
                    }
                    if (hasCjk || core.Length == 0) continue;
                    totalLatinToks++;
                    if (core.Length == 1)
                    {
                        string f = FoldDiacritics(core.ToString());
                        // Valid standalone 1-letter Latin/Vietnamese words fold to a/i/o/e/u? Keep a/i/o/e allowed;
                        // bare consonants (b,c,d,g,h,k,l,m,n,p,q,r,s,t,v,x,z) or trailing u/y split off diphthongs are garbled!
                        if (f.Length == 1 && f[0] != 'a' && f[0] != 'i' && f[0] != 'o' && f[0] != 'e')
                            straySingleLetters++;
                    }
                }
            }
            return totalLatinToks >= 24 && straySingleLetters > totalLatinToks * 0.09;
        }

        private static bool IsSymbolOnlyLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            foreach (char ch in text)
                if (char.IsLetterOrDigit(ch)) return false;
            return true;
        }

        private static int CountTotalWords(List<LyricLineDto> lines)
        {
            int total = 0;
            if (lines == null) return 0;
            foreach (var ln in lines)
            {
                if (string.IsNullOrWhiteSpace(ln.text)) continue;
                total += ln.text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
            }
            return total;
        }

        /// <summary>
        /// Cross-validates every word-synced candidate (TTML / YRC / KRC) against the ground-truth reference timeline
        /// (e.g. exact-duration LRCLIB) so a broken, MV-intro-shifted, or missing-verse file NEVER overrides complete lyrics.
        /// When alignToRef is true, phase-locks the winning word-sync track onto Spotify/LRCLIB's exact master timeline
        /// while preserving 100% of verbatim word-by-word durations inside every line!
        /// </summary>
        public static Tuple<string, List<LyricLineDto>, string, bool, string> SelectBestValidatedWordSync(
            List<Tuple<string, List<LyricLineDto>, string, bool, string>> candidates,
            List<LyricLineDto> refLines,
            long durationMs,
            bool alignToRef = false)
        {
            if (candidates == null || candidates.Count == 0) return null;

            List<LyricLineDto> refReal = null;
            long refFirst = 0, refLast = 0, refLastEnd = 0;
            int refWordCount = 0;
            if (refLines != null && refLines.Count >= 6)
            {
                refReal = refLines.Where(l => !IsSymbolOnlyLine(l.text)).ToList();
                if (refReal.Count >= 6)
                {
                    refFirst = refReal[0].timeMs;
                    refLast = refReal[refReal.Count - 1].timeMs;
                    refLastEnd = Math.Max(refLast, refReal[refReal.Count - 1].endMs);
                    refWordCount = CountTotalWords(refReal);
                }
                else refReal = null;
            }

            Tuple<string, List<LyricLineDto>, string, bool, string> best = null;
            int bestScore = int.MinValue;

            foreach (var cand in candidates)
            {
                if (cand == null || !cand.Item4 || cand.Item2 == null || !HasRealWordTimestamps(cand.Item2))
                    continue;

                var candLines = cand.Item2.Where(l => !IsSymbolOnlyLine(l.text)).ToList();
                if (candLines.Count < 4) continue;

                long candFirst = candLines[0].timeMs;
                long candLast = candLines[candLines.Count - 1].timeMs;
                string src = cand.Item5 ?? "";

                // Physical Duration Bound: reject any word-sync file whose lyrics keep starting past Spotify's track end!
                if (durationMs > 30000 && candLast > durationMs + 3500) continue;

                int score = src == "ttml" ? 45 : src == "yrc" ? 32 : 24;

                if (refReal != null)
                {
                    // Gate 1: Must NOT skip the opening verse / have an MV-intro offset!
                    if (Math.Abs(candFirst - refFirst) > 4500) continue;

                    // Gate 2: Must NOT truncate the ending or drift across the track!
                    // Supports phrase-split KRC/YRC outro lines when LRC ends with a blank vocal-end marker (refLastEnd).
                    if (candLast < refLast - 7500 || candLast > refLastEnd + 7500) continue;

                    // Gate 3: ZERO skipped middle sections! Every 18s vocal window in reference must have coverage in candidate.
                    bool skippedSection = false;
                    for (long wStart = refFirst; wStart <= refLast; wStart += 9000)
                    {
                        long wEnd = wStart + 18000;
                        int refInWin = 0;
                        for (int i = 0; i < refReal.Count; i++)
                        {
                            long t = refReal[i].timeMs;
                            if (t >= wStart && t <= wEnd) refInWin++;
                        }
                        if (refInWin >= 2)
                        {
                            bool hasCand = false;
                            for (int i = 0; i < candLines.Count; i++)
                            {
                                long t = candLines[i].timeMs;
                                if (t >= wStart - 4500 && t <= wEnd + 4500) { hasCand = true; break; }
                            }
                            if (!hasCand) { skippedSection = true; break; }
                        }
                    }
                    if (skippedSection) continue;

                    // Gate 4: Completeness — reject half-complete uploads missing >38% of lyrics
                    int candWordCount = CountTotalWords(candLines);
                    if (refWordCount >= 20 && candWordCount < refWordCount * 0.62) continue;

                    // Gate 5: Line-by-line 1:1 timestamp agreement across the entire song!
                    var absErrs = new List<long>();
                    foreach (var rl in refReal)
                    {
                        long bestErr = long.MaxValue;
                        foreach (var cl in candLines)
                        {
                            long dt = Math.Abs(cl.timeMs - rl.timeMs);
                            if (dt > 3500) continue;
                            double ov = TokenOverlap(cl.text, rl.text);
                            long effErr = ov >= 0.20 ? dt : (dt + 900);
                            if (effErr < bestErr) bestErr = effErr;
                        }
                        if (bestErr <= 3500) absErrs.Add(bestErr);
                    }

                    double matchedRatio = (double)absErrs.Count / refReal.Count;
                    if (matchedRatio < 0.62 || absErrs.Count < 4) continue;

                    absErrs.Sort();
                    long medianErr = absErrs[absErrs.Count / 2];
                    if (medianErr > 2000) continue;

                    score += Math.Max(0, 42 - (int)(medianErr / 48));
                    score += (int)(matchedRatio * 22);
                }
                else
                {
                    // No LRCLIB reference — enforce duration sanity so truncated/late uploads are still rejected
                    if (durationMs > 60000 && (candLast < durationMs * 0.42 || candFirst > durationMs * 0.45))
                        continue;
                    score += Math.Min(20, candLines.Count / 2);
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = cand;
                }
            }

            if (best != null && alignToRef && refReal != null)
            {
                best = AlignWordSyncToReference(best, refReal);
            }

            return best;
        }

        private static List<string> TokenizeOrdered(string s)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(s)) return list;
            string folded = FoldDiacritics(s);
            var cur = new StringBuilder();
            foreach (char ch in folded)
            {
                if (char.IsLetterOrDigit(ch)) cur.Append(ch);
                else if (cur.Length > 0) { list.Add(cur.ToString()); cur.Clear(); }
            }
            if (cur.Length > 0) list.Add(cur.ToString());
            return list;
        }

        private static List<LyricLineDto> CloneAndShiftLyrics(List<LyricLineDto> lines, long shiftMs)
        {
            var outList = new List<LyricLineDto>(lines.Count);
            foreach (var ln in lines)
            {
                long effShift = shiftMs < 0 ? Math.Max(-ln.timeMs, shiftMs) : shiftMs;
                long nextStart = Math.Max(0, ln.timeMs + effShift);
                long nextEnd = ln.endMs > ln.timeMs ? Math.Max(nextStart + 40, ln.endMs + effShift) : 0;
                List<LyricWordDto> nextWords = null;
                if (ln.words != null)
                {
                    nextWords = new List<LyricWordDto>(ln.words.Count);
                    foreach (var w in ln.words)
                    {
                        long ws = Math.Max(0, w.startMs + effShift);
                        long we = Math.Max(ws + 35, w.endMs + effShift);
                        nextWords.Add(new LyricWordDto
                        {
                            startMs = ws,
                            endMs = we,
                            text = w.text,
                            spaceAfter = w.spaceAfter
                        });
                    }
                }
                outList.Add(new LyricLineDto
                {
                    timeMs = nextStart,
                    endMs = nextEnd,
                    text = ln.text,
                    words = nextWords
                });
            }
            return outList;
        }

        /// <summary>
        /// Spotify-Reference Phase-Lock Alignment:
        /// Computes the robust full-song median signed offset between a validated word-sync track (KRC / YRC / TTML)
        /// and the consensus Spotify/LRCLIB timeline, eliminating MP3/Ogg master shifts (+100..+600ms V-Pop KRC lag
        /// or -600ms early NetEase YRC) while keeping 100% of verbatim per-word durations intact!
        /// </summary>
        private static Tuple<string, List<LyricLineDto>, string, bool, string> AlignWordSyncToReference(
            Tuple<string, List<LyricLineDto>, string, bool, string> winner,
            List<LyricLineDto> refReal)
        {
            if (winner == null || winner.Item2 == null || refReal == null || refReal.Count < 6)
                return winner;

            var candReal = winner.Item2.Where(l => !IsSymbolOnlyLine(l.text)).ToList();
            if (candReal.Count < 4) return winner;

            var candToks = new List<List<string>>(candReal.Count);
            for (int i = 0; i < candReal.Count; i++)
                candToks.Add(TokenizeOrdered(candReal[i].text));

            var signedDeltas = new List<long>();
            foreach (var rl in refReal)
            {
                var rToks = TokenizeOrdered(rl.text);
                if (rToks.Count == 0) continue;

                long bestAbs = long.MaxValue;
                long bestDt = 0;
                bool foundStartMatch = false;

                // Priority 1: Match opening word of line (handles phrase-split KRC cleanly without confusing second-half splits!)
                for (int j = 0; j < candReal.Count; j++)
                {
                    long dt = candReal[j].timeMs - rl.timeMs;
                    long absDt = Math.Abs(dt);
                    if (absDt > 3000 || absDt >= bestAbs) continue;
                    var ct = candToks[j];
                    if (ct.Count == 0) continue;
                    bool headMatch = string.Equals(ct[0], rToks[0], StringComparison.Ordinal)
                        || (rToks.Count >= 2 && ct.Count >= 2 && string.Equals(ct[0], rToks[1], StringComparison.Ordinal) && string.Equals(ct[1], rToks[2 < rToks.Count ? 2 : 1], StringComparison.Ordinal));
                    if (headMatch)
                    {
                        bestAbs = absDt;
                        bestDt = dt;
                        foundStartMatch = true;
                    }
                }

                // Priority 2: High token overlap fallback if OCR misspelled word #1
                if (!foundStartMatch)
                {
                    for (int j = 0; j < candReal.Count; j++)
                    {
                        long dt = candReal[j].timeMs - rl.timeMs;
                        long absDt = Math.Abs(dt);
                        if (absDt > 3000 || absDt >= bestAbs) continue;
                        if (TokenOverlap(candReal[j].text, rl.text) >= 0.55)
                        {
                            bestAbs = absDt;
                            bestDt = dt;
                            foundStartMatch = true;
                        }
                    }
                }

                if (foundStartMatch) signedDeltas.Add(bestDt);
            }

            if (signedDeltas.Count < 4) return winner;

            signedDeltas.Sort();
            long p25 = signedDeltas[signedDeltas.Count / 4];
            long medDelta = signedDeltas[signedDeltas.Count / 2];
            long p75 = signedDeltas[(signedDeltas.Count * 3) / 4];
            if ((p75 - p25) > 950) return winner;

            string src = winner.Item5 ?? "";
            long shiftMs = 0;

            if (string.Equals(src, "ttml", StringComparison.OrdinalIgnoreCase))
            {
                // Preserve Apple Music Studio TTML exact vocal alignment unless it came from a genuinely shifted master (>450ms off)!
                if (Math.Abs(medDelta - 220) > 450)
                    shiftMs = -(medDelta - 220);
            }
            else
            {
                // Lock KRC / YRC onto Spotify/LRCLIB's opening cadence (+120ms target so line switches right with Spotify
                // and word #1 illuminates slightly before the singer's voice with our UI vocal-anticipation lead!)
                long rawShift = -(medDelta - 120);
                if (Math.Abs(rawShift) >= 60)
                    shiftMs = rawShift;
            }

            if (shiftMs == 0 || Math.Abs(shiftMs) > 2400)
                return winner;

            var shifted = CloneAndShiftLyrics(winner.Item2, shiftMs);
            return Tuple.Create(winner.Item1, shifted, winner.Item3, winner.Item4, winner.Item5);
        }

        private static void ScaleLyricsTiming(List<LyricLineDto> lines, double ratio)
        {
            if (lines == null || lines.Count == 0) return;
            if (Math.Abs(ratio - 1.0) <= 0.05 || ratio < 0.70 || ratio > 1.45) return;
            foreach (var ln in lines)
            {
                ln.timeMs = (long)Math.Round(ln.timeMs * ratio);
                if (ln.endMs > 0) ln.endMs = (long)Math.Round(ln.endMs * ratio);
                if (ln.words != null)
                {
                    foreach (var w in ln.words)
                    {
                        w.startMs = (long)Math.Round(w.startMs * ratio);
                        w.endMs = Math.Max(w.startMs + 40, (long)Math.Round(w.endMs * ratio));
                    }
                }
            }
        }

        private sealed class LrclibCandidate
        {
            public string id = "";
            public string status = ""; // "synced", "plain", "instrumental"
            public List<LyricLineDto> lines = new List<LyricLineDto>();
            public string plain = "";
            public double durationSec;
            public long firstMs;
            public long lastMs;
            public long lastEndMs;
            public int realLineCount;
            public bool fromExactGet;
        }

        private static LrclibCandidate BuildLrclibCandidate(Dictionary<string, object> dict, Tuple<string, List<LyricLineDto>, string> parsed, bool fromExactGet)
        {
            if (dict == null || parsed == null) return null;
            double candSec = 0;
            if (dict.ContainsKey("duration") && dict["duration"] != null)
                double.TryParse(Convert.ToString(dict["duration"]), NumberStyles.Any, CultureInfo.InvariantCulture, out candSec);

            var c = new LrclibCandidate
            {
                id = dict.ContainsKey("id") && dict["id"] != null ? Convert.ToString(dict["id"]) : "",
                status = parsed.Item1 ?? "",
                lines = parsed.Item2 ?? new List<LyricLineDto>(),
                plain = parsed.Item3 ?? "",
                durationSec = candSec,
                fromExactGet = fromExactGet
            };

            if (c.status == "synced" && c.lines.Count > 0)
            {
                var real = c.lines.Where(l => !IsSymbolOnlyLine(l.text)).ToList();
                c.realLineCount = real.Count;
                if (real.Count > 0)
                {
                    c.firstMs = real[0].timeMs;
                    c.lastMs = real[real.Count - 1].timeMs;
                    c.lastEndMs = Math.Max(c.lastMs, real[real.Count - 1].endMs);
                }
            }
            return c;
        }

        private static long ComputeMedian(List<long> vals)
        {
            if (vals == null || vals.Count == 0) return 0;
            var sorted = new List<long>(vals);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }

        private static bool IsPhysicallyCorruptedSingleRow(LrclibCandidate c, long durationMs)
        {
            if (c == null || durationMs <= 30000) return false;
            long endMs = Math.Max(c.lastMs, c.lastEndMs);
            // 1. Extreme YouTube MV overshoot (>6s past end of Spotify audio!)
            if (c.lastMs > durationMs + 6000) return true;
            // 2. Extreme truncated original pasted onto an extended Remix (e.g. 4:24 pasted onto 7:26!)
            if (durationMs >= 150000)
            {
                double cov = (double)endMs / durationMs;
                long missingTailMs = durationMs - endMs;
                if (cov < 0.62 && missingTailMs > 105000) return true;
            }
            return false;
        }

        /// <summary>
        /// Multi-Source Timeline Consensus Engine (Universal for ALL tracks & variants):
        /// Merges LRCLIB /api/get + ALL valid /api/search rows, clusters them by (firstMs, lastMs),
        /// enforces Physical Duration Overshoot & Tail-Truncation Shields, and cross-votes each cluster
        /// against AMLL TTML / NetEase YRC / Kugou KRC (5-gate full-song match).
        /// Guarantees YouTube-MV overshoots (Lạc Trôi 4:05 on 3:53, Hãy Trao Cho Anh 4:11 on 4:05)
        /// and truncated original pastes (4:24 pasted onto 7:26 Remix) NEVER win!
        /// </summary>
        private static LrclibCandidate SelectConsensusLrclibReference(
            List<LrclibCandidate> candidates,
            List<Tuple<string, List<LyricLineDto>, string, bool, string>> wordCands,
            long durationMs)
        {
            if (candidates == null) return null;
            var synced = candidates.Where(c => c != null && c.status == "synced" && c.realLineCount >= 4).ToList();
            if (synced.Count == 0) return null;
            if (synced.Count == 1)
                return IsPhysicallyCorruptedSingleRow(synced[0], durationMs) ? null : synced[0];

            double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;

            // Deterministic sort: closest duration first, then opening timestamp
            synced = synced
                .OrderBy(c => expectedSec > 15 && c.durationSec > 15 ? Math.Abs(c.durationSec - expectedSec) : 0.0)
                .ThenBy(c => c.firstMs)
                .ToList();

            // Cluster uploads sharing the same timeline (within ±1.8s start & ±5.5s end)
            var clusters = new List<List<LrclibCandidate>>();
            foreach (var c in synced)
            {
                List<LrclibCandidate> target = null;
                foreach (var cl in clusters)
                {
                    var rep = cl[0];
                    if (Math.Abs(c.firstMs - rep.firstMs) <= 1800 && Math.Abs(c.lastMs - rep.lastMs) <= 5500)
                    {
                        target = cl;
                        break;
                    }
                }
                if (target != null) target.Add(c);
                else clusters.Add(new List<LrclibCandidate> { c });
            }

            // Compute best physically-valid coverage among exact-duration clusters so truncated wrong-version pastes are penalized
            double maxExactCoverage = 0;
            if (durationMs > 90000)
            {
                foreach (var cl in clusters)
                {
                    double minDiff = expectedSec > 15 ? cl.Min(x => x.durationSec > 15 ? Math.Abs(x.durationSec - expectedSec) : 99.0) : 0;
                    long medLast = ComputeMedian(cl.Select(x => x.lastMs).ToList());
                    long medEnd = ComputeMedian(cl.Select(x => Math.Max(x.lastMs, x.lastEndMs)).ToList());
                    if ((expectedSec <= 15 || minDiff <= 5.0) && medLast <= durationMs + 3000)
                    {
                        double cov = (double)medEnd / durationMs;
                        if (cov <= 1.05 && cov > maxExactCoverage) maxExactCoverage = cov;
                    }
                }
            }

            List<LrclibCandidate> winningCluster = null;
            int winningScore = int.MinValue;

            foreach (var cl in clusters)
            {
                long medFirst = ComputeMedian(cl.Select(x => x.firstMs).ToList());
                long medLast = ComputeMedian(cl.Select(x => x.lastMs).ToList());
                long medEnd = ComputeMedian(cl.Select(x => Math.Max(x.lastMs, x.lastEndMs)).ToList());

                // Pick cluster's median representative for 5-gate cross-provider validation
                var rep = cl
                    .OrderBy(x => Math.Abs(x.firstMs - medFirst) + Math.Abs(x.lastMs - medLast) / 2)
                    .First();

                // 1. LRCLIB majority votes (capped slightly so 2 corrupted MV clones can't overwhelm physical bounds)
                int score = Math.Min(cl.Count, 5) * 32;

                // 2. Exact duration closeness
                double bestDurDiff = expectedSec > 15 ? cl.Min(x => x.durationSec > 15 ? Math.Abs(x.durationSec - expectedSec) : 20.0) : 0;
                if (expectedSec > 15)
                {
                    if (bestDurDiff <= 2.5) score += 24;
                    else if (bestDurDiff <= 5.5) score += 12;
                    else if (bestDurDiff > 9.0) score -= 18;
                }

                // 3. Physical Duration Overshoot Shield (kills YouTube MV timelines running past Spotify's song end!)
                if (durationMs > 30000)
                {
                    if (medLast > durationMs + 3000) score -= 160;
                    else if (medEnd > durationMs + 5000) score -= 120;
                }

                // 4. Physical Tail-Truncation Shield (kills 4:24 original pasted onto 7:26 remix!)
                if (durationMs >= 150000)
                {
                    double cov = (double)medEnd / durationMs;
                    long missingTailMs = durationMs - medEnd;
                    if (cov < 0.66 && missingTailMs > 90000) score -= 130;
                    else if (maxExactCoverage >= 0.86 && cov < 0.80) score -= 50;
                }
                else if (durationMs > 90000 && maxExactCoverage >= 0.86)
                {
                    double cov = (double)medEnd / durationMs;
                    if (cov < 0.80) score -= 45;
                }

                // 5. Cross-Provider Full-Song Agreement (each distinct agreeing TTML/YRC/KRC provider = +55!)
                if (wordCands != null && wordCands.Count > 0)
                {
                    var agreeingProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var wc in wordCands)
                    {
                        if (wc == null) continue;
                        string src = wc.Item5 ?? "";
                        if (agreeingProviders.Contains(src)) continue;
                        var single = new List<Tuple<string, List<LyricLineDto>, string, bool, string>> { wc };
                        if (SelectBestValidatedWordSync(single, rep.lines, durationMs) != null)
                            agreeingProviders.Add(src);
                    }
                    score += agreeingProviders.Count * 55;
                }

                if (score > winningScore)
                {
                    winningScore = score;
                    winningCluster = cl;
                }
            }

            if (winningCluster == null || winningCluster.Count == 0) return null;

            long winMedFirst = ComputeMedian(winningCluster.Select(x => x.firstMs).ToList());
            long winMedLast = ComputeMedian(winningCluster.Select(x => x.lastMs).ToList());

            var winner = winningCluster
                .OrderBy(x => (expectedSec > 15 && x.durationSec > 15 && Math.Abs(x.durationSec - expectedSec) <= 2.5) ? 0 : 1)
                .ThenBy(x => Math.Abs(x.firstMs - winMedFirst) + Math.Abs(x.lastMs - winMedLast) / 2)
                .ThenBy(x => (x.fromExactGet && Math.Abs(x.firstMs - winMedFirst) <= 400) ? 0 : 1)
                .First();

            // Final safeguard: if even the highest-scoring cluster is physically impossible, reject instead of playing wrong sync!
            if (winningScore < -40 && IsPhysicallyCorruptedSingleRow(winner, durationMs))
                return null;

            return winner;
        }

        /// <summary>
        /// Safeguard when LRCLIB only has 1 lone row that disagreed with ALL word-sync providers:
        /// 1. If 2+ independent word-sync providers (e.g. NetEase + Kugou) agree line-by-line across the full song, trust them over 1 lone LRCLIB row.
        /// 2. If the lone LRCLIB row is severely truncated (&lt;78% duration) while a validated word-sync covers &gt;=86%, trust full-coverage word-sync.
        /// </summary>
        private static Tuple<string, List<LyricLineDto>, string, bool, string> FindCrossProviderWordConsensus(
            List<Tuple<string, List<LyricLineDto>, string, bool, string>> wordCands,
            LrclibCandidate loneLrclib,
            long durationMs)
        {
            if (wordCands == null || wordCands.Count == 0) return null;

            // Rule 1: 2+ distinct word-sync providers agreeing on all 5 gates with each other
            if (wordCands.Count >= 2)
            {
                var agreeing = new List<Tuple<string, List<LyricLineDto>, string, bool, string>>();
                for (int i = 0; i < wordCands.Count; i++)
                {
                    var a = wordCands[i];
                    if (a == null || !a.Item4 || a.Item2 == null || !HasRealWordTimestamps(a.Item2)) continue;
                    string srcA = a.Item5 ?? "";
                    bool matchedOtherProvider = false;
                    for (int j = 0; j < wordCands.Count; j++)
                    {
                        if (i == j) continue;
                        var b = wordCands[j];
                        if (b == null || !b.Item4 || b.Item2 == null) continue;
                        if (string.Equals(srcA, b.Item5 ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                        var singleA = new List<Tuple<string, List<LyricLineDto>, string, bool, string>> { a };
                        if (SelectBestValidatedWordSync(singleA, b.Item2, durationMs) != null)
                        {
                            matchedOtherProvider = true;
                            break;
                        }
                    }
                    if (matchedOtherProvider) agreeing.Add(a);
                }
                if (agreeing.Count > 0)
                {
                    var picked = SelectBestValidatedWordSync(agreeing, null, durationMs);
                    if (picked != null) return picked;
                }
            }

            // Rule 2: Lone LRCLIB row severely truncated (<78% of duration) vs full-coverage word-sync (>=86%)
            if (loneLrclib != null && durationMs > 90000)
            {
                double loneCov = (double)Math.Max(loneLrclib.lastMs, loneLrclib.lastEndMs) / durationMs;
                if (loneCov < 0.78)
                {
                    var fullCands = new List<Tuple<string, List<LyricLineDto>, string, bool, string>>();
                    foreach (var wc in wordCands)
                    {
                        if (wc == null || !wc.Item4 || wc.Item2 == null || !HasRealWordTimestamps(wc.Item2)) continue;
                        var real = wc.Item2.Where(l => !IsSymbolOnlyLine(l.text)).ToList();
                        if (real.Count < 8) continue;
                        long wFirst = real[0].timeMs;
                        long wLast = Math.Max(real[real.Count - 1].timeMs, real[real.Count - 1].endMs);
                        if (wFirst <= durationMs * 0.35 && wLast >= durationMs * 0.86 && wLast <= durationMs + 6000)
                            fullCands.Add(wc);
                    }
                    if (fullCands.Count > 0)
                    {
                        var picked = SelectBestValidatedWordSync(fullCands, null, durationMs);
                        if (picked != null) return picked;
                    }
                }
            }

            return null;
        }

        private Tuple<string, List<LyricLineDto>, string, bool, string> FetchLyrics(string title, string artist, string album, long durationMs)
        {
            // 0. Instrumental Track Shield: explicit instrumental albums/tracks NEVER receive fan-uploaded rap overlays!
            if (Regex.IsMatch(album ?? "", @"\b(instrumental|karaoke|off\s*vocal)\b", RegexOptions.IgnoreCase)
                || Regex.IsMatch(title ?? "", @"\b(instrumental|karaoke|off\s*vocal)\b", RegexOptions.IgnoreCase))
            {
                return Tuple.Create("instrumental", new List<LyricLineDto>(), "", false, "instrumental");
            }

            string cleanTitle = CleanTitle(title);
            string variantTitle = CleanTitlePreserveArrangement(title);
            string primaryArtist = CleanArtist(artist);
            bool isArrangementVariant = IsArrangementVariantTitle(title);
            // ONLY linear speed-change versions (Slowed / Sped Up / Nightcore / Reverb) may tempo-stretch original lyrics!
            // Different arrangements (Remix / Club / Drill / Live / Acoustic / Softer / Mashup) MUST NEVER steal original timestamps!
            bool isTempoVariant = !isArrangementVariant && TempoVariantRegex.IsMatch(title ?? "");
            string queryTitle = isArrangementVariant ? variantTitle : cleanTitle;
            string expectedTitleForExact = isArrangementVariant ? variantTitle : (isTempoVariant ? title : cleanTitle);

            Tuple<string, List<LyricLineDto>, string> plainFallback = null;
            bool sawInstrumental = false;

            // Kick off REAL 3-Provider Word-by-Word Karaoke (AMLL TTML + NetEase YRC + Kugou KRC) IN PARALLEL!
            // Launching NCM and Kugou as separate tasks guarantees a slow provider NEVER blocks an already-finished winner!
            Task<List<Tuple<string, List<LyricLineDto>, string, bool, string>>> ncmWordTask = null;
            Task<List<Tuple<string, List<LyricLineDto>, string, bool, string>>> kugouWordTask = null;
            if (!string.IsNullOrWhiteSpace(queryTitle) && !string.IsNullOrWhiteSpace(primaryArtist))
            {
                string wordExpected = isArrangementVariant ? variantTitle : cleanTitle;
                ncmWordTask = Task.Run(() => TryNetEaseWordCandidates(queryTitle, wordExpected, primaryArtist, durationMs, isTempoVariant));
                kugouWordTask = Task.Run(() => TryKugouKrcCandidates(queryTitle, wordExpected, primaryArtist, durationMs, isTempoVariant));
            }

            Func<int, List<Tuple<string, List<LyricLineDto>, string, bool, string>>> collectWordCandidates = (waitMs) =>
            {
                var list = new List<Tuple<string, List<LyricLineDto>, string, bool, string>>();
                var pending = new List<Task>();
                if (ncmWordTask != null && !ncmWordTask.IsCompleted) pending.Add(ncmWordTask);
                if (kugouWordTask != null && !kugouWordTask.IsCompleted) pending.Add(kugouWordTask);
                if (pending.Count > 0)
                {
                    try { Task.WaitAll(pending.ToArray(), waitMs); } catch { }
                }
                if (ncmWordTask != null && ncmWordTask.IsCompleted && ncmWordTask.Result != null)
                    list.AddRange(ncmWordTask.Result);
                if (kugouWordTask != null && kugouWordTask.IsCompleted && kugouWordTask.Result != null)
                    list.AddRange(kugouWordTask.Result);
                return list;
            };

            Func<Tuple<string, List<LyricLineDto>, string>, string, Tuple<string, List<LyricLineDto>, string, bool, string>> finalizeLineOrWord = (lineRes, srcName) =>
            {
                // Cross-validate & Spotify-phase-lock word-sync candidates against the ground-truth reference timeline!
                var cands = collectWordCandidates(3600);
                if (cands.Count > 0)
                {
                    var validated = SelectBestValidatedWordSync(cands, lineRes.Item2, durationMs, alignToRef: true);
                    if (validated != null) return validated;
                }
                bool enhWord = HasRealWordTimestamps(lineRes.Item2);
                return Tuple.Create(lineRes.Item1, lineRes.Item2, lineRes.Item3, enhWord, srcName);
            };

            // === STAGE 1 (UNIVERSAL FOR ALL TRACKS — Standard, Remix, Acoustic, Live, Softer, Slowed!):
            //     MULTI-SOURCE TIMELINE CONSENSUS (LRCLIB /api/get + /api/search + AMLL/NetEase/Kugou) ===
            // NEVER blindly trust a single /api/get row — vote across all agreeing rows, reject YouTube MV overshoots
            // and truncated original pastes (like 4:24 pasted onto 7:26 Remix)!
            {
                var getTask = Task.Run(() => TryLrclibGetRaw(title, primaryArtist, album, durationMs, scaleToMs: 0));
                Task<List<LrclibCandidate>> searchTask = !string.IsNullOrWhiteSpace(primaryArtist)
                    ? Task.Run(() => TryLrclibSearchCandidates(
                        queryTitle + " " + primaryArtist,
                        expectedTitleForExact,
                        primaryArtist,
                        durationMs,
                        requireArtist: true,
                        allowStretch: false,
                        keepRawTitle: isTempoVariant))
                    : null;

                var lrcTasks = new List<Task> { getTask };
                if (searchTask != null) lrcTasks.Add(searchTask);
                try { Task.WaitAll(lrcTasks.ToArray(), 5200); } catch { }

                var allLrclib = new List<LrclibCandidate>();
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Action<LrclibCandidate> addCand = (c) =>
                {
                    if (c == null) return;
                    if (!string.IsNullOrEmpty(c.id))
                    {
                        if (!seenIds.Add(c.id)) return;
                    }
                    if (c.status == "synced") allLrclib.Add(c);
                    else if (c.status == "plain" && plainFallback == null) plainFallback = Tuple.Create("plain", c.lines, c.plain);
                    else if (c.status == "instrumental") sawInstrumental = true;
                };

                if (getTask.IsCompleted) addCand(getTask.Result);
                if (searchTask != null && searchTask.IsCompleted && searchTask.Result != null)
                {
                    foreach (var sc in searchTask.Result) addCand(sc);
                }

                // Secondary exact /api/get when raw title had noise tags like "(Official Audio)" (NEVER strips Remix/Drill/Acoustic!)
                if (allLrclib.Count == 0 && !isTempoVariant && !string.Equals(queryTitle, title, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(queryTitle))
                {
                    addCand(TryLrclibGetRaw(queryTitle, primaryArtist, "", durationMs, scaleToMs: 0));
                }

                if (allLrclib.Count > 0)
                {
                    var wordCands = collectWordCandidates(3400);
                    var consensusRef = SelectConsensusLrclibReference(allLrclib, wordCands, durationMs);
                    if (consensusRef != null)
                    {
                        if (wordCands.Count > 0)
                        {
                            var validated = SelectBestValidatedWordSync(wordCands, consensusRef.lines, durationMs, alignToRef: true);
                            if (validated != null) return validated;

                            if (allLrclib.Count == 1)
                            {
                                var crossWin = FindCrossProviderWordConsensus(wordCands, consensusRef, durationMs);
                                if (crossWin != null) return crossWin;
                            }
                        }
                        bool enhWord = HasRealWordTimestamps(consensusRef.lines);
                        return Tuple.Create("synced", consensusRef.lines, consensusRef.plain, enhWord, "lrclib");
                    }
                    else if (wordCands.Count > 0 && allLrclib.Count == 1)
                    {
                        // Single LRCLIB row was physically corrupted -> see if word-sync providers have a clean full-song match!
                        var crossWin = FindCrossProviderWordConsensus(wordCands, allLrclib[0], durationMs);
                        if (crossWin != null) return crossWin;
                    }
                }
            }

            // === STAGE 2 (STRICTLY TEMPO VARIANTS ONLY: Slowed / Sped Up / Nightcore / Reverb):
            //     MODE-DURATION CLUSTER TEMPO SCALING FROM ORIGINAL RECORDING ===
            if (isTempoVariant && !string.IsNullOrWhiteSpace(primaryArtist))
            {
                var searched = TryLrclibSearch(cleanTitle + " " + primaryArtist, cleanTitle, primaryArtist, durationMs, requireArtist: true, allowStretch: true, keepRawTitle: false);
                if (searched != null)
                {
                    if (searched.Item1 == "synced") return finalizeLineOrWord(searched, "lrclib");
                    if (searched.Item1 == "plain" && plainFallback == null) plainFallback = searched;
                    if (searched.Item1 == "instrumental") sawInstrumental = true;
                }

                if (!string.Equals(cleanTitle, title, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cleanTitle))
                {
                    var scaledExact = TryLrclibGet(cleanTitle, primaryArtist, "", 0, scaleToMs: durationMs);
                    if (scaledExact != null)
                    {
                        if (scaledExact.Item1 == "synced") return finalizeLineOrWord(scaledExact, "lrclib");
                        if (scaledExact.Item1 == "plain" && plainFallback == null) plainFallback = scaledExact;
                        if (scaledExact.Item1 == "instrumental") sawInstrumental = true;
                    }
                }
            }

            // Check if parallel Word-Sync found validated word-level lyrics when LRCLIB had no synced entry!
            if (!sawInstrumental)
            {
                var cands = collectWordCandidates(2800);
                if (cands.Count > 0)
                {
                    var validated = SelectBestValidatedWordSync(cands, null, durationMs);
                    if (validated != null) return validated;
                }
            }

            // 5. Karalyr open synced lyrics mirror (LRCLIB-compatible schema)
            if (!string.IsNullOrWhiteSpace(primaryArtist))
            {
                var karalyr = TryLrclibSearch(queryTitle + " " + primaryArtist, expectedTitleForExact, primaryArtist, durationMs,
                    requireArtist: true, allowStretch: isTempoVariant, keepRawTitle: false, baseUrl: "https://www.karalyr.com");
                if (karalyr != null)
                {
                    if (karalyr.Item1 == "synced") return Tuple.Create(karalyr.Item1, karalyr.Item2, karalyr.Item3, HasRealWordTimestamps(karalyr.Item2), "karalyr");
                    if (karalyr.Item1 == "plain" && plainFallback == null) plainFallback = karalyr;
                    if (karalyr.Item1 == "instrumental") sawInstrumental = true;
                }
            }

            // 6. NetEase Cloud Music public synced LRC fallback (strict symmetric variant & duration gate!)
            if (!string.IsNullOrWhiteSpace(primaryArtist))
            {
                var ne = TryNetEaseLyrics(queryTitle, isArrangementVariant ? variantTitle : cleanTitle, primaryArtist, durationMs, isTempoVariant);
                if (ne != null)
                {
                    if (ne.Item1 == "synced") return Tuple.Create(ne.Item1, ne.Item2, ne.Item3, HasRealWordTimestamps(ne.Item2), "netease");
                    if (ne.Item1 == "plain" && plainFallback == null) plainFallback = ne;
                    if (ne.Item1 == "instrumental") sawInstrumental = true;
                }
            }

            // 7. QQ Music public synced LRC fallback (strict Artist + Title + Variant + Duration gate!)
            if (!string.IsNullOrWhiteSpace(primaryArtist))
            {
                var qq = TryQqMusicLyrics(queryTitle, isArrangementVariant ? variantTitle : cleanTitle, primaryArtist, durationMs, isTempoVariant);
                if (qq != null)
                {
                    if (qq.Item1 == "synced") return Tuple.Create(qq.Item1, qq.Item2, qq.Item3, HasRealWordTimestamps(qq.Item2), "qq");
                    if (qq.Item1 == "plain" && plainFallback == null) plainFallback = qq;
                    if (qq.Item1 == "instrumental") sawInstrumental = true;
                }
            }

            if (plainFallback != null) return Tuple.Create(plainFallback.Item1, plainFallback.Item2, plainFallback.Item3, false, "plain");
            if (sawInstrumental) return Tuple.Create("instrumental", new List<LyricLineDto>(), "", false, "instrumental");
            return Tuple.Create("none", new List<LyricLineDto>(), "", false, "");
        }

        private LrclibCandidate TryLrclibGetRaw(string title, string artist, string album, long durationMs, long scaleToMs = 0)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist)) return null;
            try
            {
                string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title)
                    + "&artist_name=" + Uri.EscapeDataString(artist);
                if (!string.IsNullOrWhiteSpace(album))
                    url += "&album_name=" + Uri.EscapeDataString(album);
                if (durationMs > 5000)
                    url += "&duration=" + (durationMs / 1000);

                string json = HttpGet(url, 4500);
                var dict = JsonUtil.DeserializeDict(json);
                if (dict == null || dict.ContainsKey("statusCode")) return null;

                // Double-check returned artist, title & symmetric arrangement-variant parity!
                string retTitle = dict.ContainsKey("trackName") ? Convert.ToString(dict["trackName"]) : "";
                string retArtist = dict.ContainsKey("artistName") ? Convert.ToString(dict["artistName"]) : "";
                if (HasMismatchedVariantTag(retTitle, title, allowTempoStretch: scaleToMs > 0)) return null;
                string retCore = CleanTitle(retTitle);
                string expCore = CleanTitle(title);
                bool titleOk = Norm(retTitle) == Norm(title) || Norm(retCore) == Norm(expCore)
                    || TokenOverlap(retCore, expCore) >= 0.65 || TokenOverlap(retTitle, title) >= 0.65;
                if (!titleOk) return null;
                if (!ArtistListMatches(retArtist, artist)) return null;

                var parsed = ParseLrclibEntry(dict, scaleToMs);
                return BuildLrclibCandidate(dict, parsed, fromExactGet: true);
            }
            catch { return null; }
        }

        private Tuple<string, List<LyricLineDto>, string> TryLrclibGet(string title, string artist, string album, long durationMs, long scaleToMs = 0)
        {
            var raw = TryLrclibGetRaw(title, artist, album, durationMs, scaleToMs);
            if (raw == null) return null;
            return Tuple.Create(raw.status, raw.lines, raw.plain);
        }

        private List<LrclibCandidate> TryLrclibSearchCandidates(
            string query,
            string expectedTitle,
            string expectedArtist,
            long durationMs,
            bool requireArtist,
            bool allowStretch,
            bool keepRawTitle = false,
            string baseUrl = "https://lrclib.net")
        {
            var results = new List<LrclibCandidate>();
            try
            {
                string url = baseUrl.TrimEnd('/') + "/api/search?q=" + Uri.EscapeDataString(query.Trim());
                string json = HttpGet(url, 4800);
                var arr = JsonUtil.Deserialize<List<Dictionary<string, object>>>(json);
                if (arr == null || arr.Count == 0) return results;

                string expCore = keepRawTitle ? expectedTitle : CleanTitle(expectedTitle);
                string nt = Norm(expCore);
                string na = Norm(expectedArtist);
                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;

                foreach (var item in arr)
                {
                    string synced = item.ContainsKey("syncedLyrics") ? Convert.ToString(item["syncedLyrics"]) : "";
                    string plain = item.ContainsKey("plainLyrics") ? Convert.ToString(item["plainLyrics"]) : "";
                    bool isInst = item.ContainsKey("instrumental") && item["instrumental"] != null && Convert.ToBoolean(item["instrumental"]);

                    string rawTitle = item.ContainsKey("trackName") ? Convert.ToString(item["trackName"]) : "";
                    string rawArtist = item.ContainsKey("artistName") ? Convert.ToString(item["artistName"]) : "";

                    string strippedTitle = rawTitle;
                    int sep = rawTitle.IndexOf(" - ", StringComparison.Ordinal);
                    if (sep > 0 && !string.IsNullOrEmpty(na) && Norm(rawTitle.Substring(0, sep)).Contains(na))
                        strippedTitle = rawTitle.Substring(sep + 3).Trim();

                    if (HasMismatchedVariantTag(strippedTitle, expectedTitle, allowTempoStretch: allowStretch)) continue;

                    string cmpTitle = keepRawTitle ? strippedTitle : CleanTitle(strippedTitle);
                    string it = Norm(cmpTitle);
                    bool titleExact = !string.IsNullOrEmpty(nt) && (it == nt || Norm(strippedTitle) == Norm(expectedTitle));
                    double titleOverlap = TokenOverlap(cmpTitle, expCore);
                    bool titleGood = titleExact || titleOverlap >= (keepRawTitle ? 0.85 : 0.72);
                    if (!titleGood) continue;
                    if (!requireArtist && !titleExact) continue;

                    bool artistGood = !string.IsNullOrEmpty(na) && ArtistListMatches(rawArtist, expectedArtist);
                    if (requireArtist && !artistGood) continue;

                    if (isInst && string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain))
                    {
                        results.Add(BuildLrclibCandidate(item, Tuple.Create("instrumental", new List<LyricLineDto>(), ""), fromExactGet: false));
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) continue;

                    double candSec = 0;
                    if (item.ContainsKey("duration") && item["duration"] != null)
                        double.TryParse(Convert.ToString(item["duration"]), NumberStyles.Any, CultureInfo.InvariantCulture, out candSec);

                    if (expectedSec > 15 && candSec > 15)
                    {
                        double diff = Math.Abs(candSec - expectedSec);
                        double ratio = expectedSec / candSec;
                        if (allowStretch)
                        {
                            if (ratio < 0.70 || ratio > 1.45) continue;
                        }
                        else
                        {
                            if (diff > 14) continue;
                        }
                    }

                    var parsed = ParseLrclibEntry(item, allowStretch ? durationMs : 0);
                    var built = BuildLrclibCandidate(item, parsed, fromExactGet: false);
                    if (built != null) results.Add(built);
                }
            }
            catch { }
            return results;
        }

        private Tuple<string, List<LyricLineDto>, string> TryLrclibSearch(
            string query,
            string expectedTitle,
            string expectedArtist,
            long durationMs,
            bool requireArtist,
            bool allowStretch,
            bool keepRawTitle = false,
            string baseUrl = "https://lrclib.net")
        {
            try
            {
                string url = baseUrl.TrimEnd('/') + "/api/search?q=" + Uri.EscapeDataString(query.Trim());
                string json = HttpGet(url, 4800);
                var arr = JsonUtil.Deserialize<List<Dictionary<string, object>>>(json);
                if (arr == null || arr.Count == 0) return null;

                string expCore = keepRawTitle ? expectedTitle : CleanTitle(expectedTitle);
                string nt = Norm(expCore);
                string na = Norm(expectedArtist);
                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;

                // First pass: collect valid candidates and compute duration cluster counts (so official album duration beats trimmed uploads!)
                var validCandidates = new List<Tuple<Dictionary<string, object>, double, int>>();
                var durBuckets = new Dictionary<int, int>(); // rounded to 2-second buckets
                bool sawInstrumentalMatch = false;

                foreach (var item in arr)
                {
                    string synced = item.ContainsKey("syncedLyrics") ? Convert.ToString(item["syncedLyrics"]) : "";
                    string plain = item.ContainsKey("plainLyrics") ? Convert.ToString(item["plainLyrics"]) : "";
                    bool isInst = item.ContainsKey("instrumental") && item["instrumental"] != null && Convert.ToBoolean(item["instrumental"]);

                    string rawTitle = item.ContainsKey("trackName") ? Convert.ToString(item["trackName"]) : "";
                    string rawArtist = item.ContainsKey("artistName") ? Convert.ToString(item["artistName"]) : "";

                    // Handle LRCLIB titles formatted as "Artist1, Artist2 - TrackName"
                    string strippedTitle = rawTitle;
                    int sep = rawTitle.IndexOf(" - ", StringComparison.Ordinal);
                    if (sep > 0 && !string.IsNullOrEmpty(na) && Norm(rawTitle.Substring(0, sep)).Contains(na))
                    {
                        strippedTitle = rawTitle.Substring(sep + 3).Trim();
                    }

                    if (HasMismatchedVariantTag(strippedTitle, expectedTitle, allowTempoStretch: allowStretch)) continue;

                    string cmpTitle = keepRawTitle ? strippedTitle : CleanTitle(strippedTitle);
                    string it = Norm(cmpTitle);
                    string ia = Norm(CleanArtist(rawArtist));

                    // Strict Title gate
                    bool titleExact = !string.IsNullOrEmpty(nt) && (it == nt || Norm(strippedTitle) == Norm(expectedTitle));
                    double titleOverlap = TokenOverlap(cmpTitle, expCore);
                    bool titleGood = titleExact || titleOverlap >= (keepRawTitle ? 0.85 : 0.72);
                    if (!titleGood) continue;
                    if (!requireArtist && !titleExact) continue;

                    // Strict Artist gate
                    bool artistExact = !string.IsNullOrEmpty(na) && (ia == na || Norm(rawArtist) == na);
                    bool artistGood = artistExact || (!string.IsNullOrEmpty(na) && ArtistListMatches(rawArtist, expectedArtist));
                    if (requireArtist && !artistGood) continue;

                    if (isInst && string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain))
                    {
                        sawInstrumentalMatch = true;
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) continue;

                    double candSec = 0;
                    if (item.ContainsKey("duration") && item["duration"] != null)
                        double.TryParse(Convert.ToString(item["duration"]), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out candSec);

                    if (expectedSec > 15 && candSec > 15)
                    {
                        double diff = Math.Abs(candSec - expectedSec);
                        double ratio = expectedSec / candSec;
                        if (allowStretch)
                        {
                            if (ratio < 0.70 || ratio > 1.45) continue;
                        }
                        else
                        {
                            if (diff > 14) continue;
                        }
                    }

                    int baseScore = 0;
                    if (!string.IsNullOrWhiteSpace(synced)) baseScore += 55; // Strong preference for real synced timestamps!
                    if (titleExact) baseScore += 50;
                    else baseScore += (int)(titleOverlap * 36);
                    if (artistExact) baseScore += 50;
                    else if (artistGood) baseScore += 34;

                    if (candSec > 15 && !string.IsNullOrWhiteSpace(synced))
                    {
                        int bucket = (int)Math.Round(candSec / 2.0);
                        durBuckets[bucket] = (durBuckets.ContainsKey(bucket) ? durBuckets[bucket] : 0) + 1;
                    }

                    validCandidates.Add(Tuple.Create(item, candSec, baseScore));
                }

                // Find the most frequent ORIGINAL duration cluster (strictly shorter than slowed expectedSec if slowed)
                // This detects LRCLIB uploads where someone slapped original unscaled timestamps onto a Slowed duration!
                double originalClusterSec = 0;
                int bestClusterHits = 0;
                if (allowStretch && expectedSec > 30)
                {
                    foreach (var kv in durBuckets)
                    {
                        double bSec = kv.Key * 2.0;
                        if (bSec < expectedSec * 0.91 && bSec > expectedSec * 0.68)
                        {
                            if (kv.Value > bestClusterHits || (kv.Value == bestClusterHits && bSec > originalClusterSec))
                            {
                                bestClusterHits = kv.Value;
                                originalClusterSec = bSec;
                            }
                        }
                    }
                }

                Dictionary<string, object> best = null;
                int bestScore = -1;

                foreach (var c in validCandidates)
                {
                    var item = c.Item1;
                    double candSec = c.Item2;
                    int score = c.Item3;

                    if (expectedSec > 15 && candSec > 15)
                    {
                        double diff = Math.Abs(candSec - expectedSec);
                        if (!allowStretch)
                        {
                            score += Math.Max(0, 36 - (int)(diff * 3));
                        }
                        else
                        {
                            int bucket = (int)Math.Round(candSec / 2.0);
                            int clusterCount = durBuckets.ContainsKey(bucket) ? durBuckets[bucket] : 0;
                            if (diff <= 4) score += 26;
                            score += Math.Min(28, clusterCount * 9);
                            double ratio = expectedSec / candSec;
                            if (ratio >= 1.06 && ratio <= 1.26) score += 10;
                        }
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = item;
                    }
                }

                int minScore = requireArtist ? 80 : 75;
                if (best != null && bestScore >= minScore)
                    return ParseLrclibEntry(best, allowStretch ? durationMs : 0, originalClusterSec);

                if (sawInstrumentalMatch)
                    return Tuple.Create("instrumental", new List<LyricLineDto>(), "");
            }
            catch { }
            return null;
        }

        private Tuple<string, List<LyricLineDto>, string> ParseLrclibEntry(Dictionary<string, object> dict, long scaleToDurationMs = 0, double knownOriginalSec = 0)
        {
            if (dict == null) return null;
            string synced = dict.ContainsKey("syncedLyrics") ? Convert.ToString(dict["syncedLyrics"]) : "";
            string plain = dict.ContainsKey("plainLyrics") ? Convert.ToString(dict["plainLyrics"]) : "";
            bool isInst = dict.ContainsKey("instrumental") && dict["instrumental"] != null && Convert.ToBoolean(dict["instrumental"]);

            if (!string.IsNullOrWhiteSpace(synced))
            {
                var lines = ParseLrc(synced);
                if (lines.Count > 0)
                {
                    // Auto-stretch synced timestamps for Slowed / Sped Up versions so karaoke stays in exact tempo!
                    // Also detects corrupted LRCLIB uploads where a Slowed entry carries unscaled original timestamps!
                    double candSec = 0;
                    if (scaleToDurationMs > 15000 && dict.ContainsKey("duration") && dict["duration"] != null
                        && double.TryParse(Convert.ToString(dict["duration"]), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out candSec)
                        && candSec > 15)
                    {
                        double targetSec = scaleToDurationMs / 1000.0;
                        double lastLineSec = lines[lines.Count - 1].timeMs / 1000.0;
                        double baseSec = candSec;

                        if (knownOriginalSec > 15 && Math.Abs(candSec - targetSec) <= 8 && lastLineSec <= knownOriginalSec + 2.0 && knownOriginalSec < targetSec * 0.91)
                        {
                            baseSec = knownOriginalSec; // Unscaled original LRC copied onto Slowed entry!
                        }

                        double ratio = targetSec / baseSec;
                        // NEVER return unscaled timestamps when tempo ratio is out of realistic Slowed/Sped-Up range!
                        if (ratio < 0.70 || ratio > 1.45)
                        {
                            return !string.IsNullOrWhiteSpace(plain)
                                ? Tuple.Create("plain", new List<LyricLineDto>(), plain.Trim())
                                : null;
                        }
                        ScaleLyricsTiming(lines, ratio);
                    }
                    return Tuple.Create("synced", lines, plain ?? "");
                }
            }
            if (!string.IsNullOrWhiteSpace(plain))
            {
                return Tuple.Create("plain", new List<LyricLineDto>(), plain.Trim());
            }
            if (isInst)
            {
                return Tuple.Create("instrumental", new List<LyricLineDto>(), "");
            }
            return null;
        }

        private static readonly Regex EnhancedWordTagRegex = new Regex(@"<(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?>([^<]*)", RegexOptions.Compiled);
        private static readonly Regex CreditLineRegex = new Regex(@"^(?:作词|作曲|编曲|制作人|录音|混音|母带|监制|词|曲|和声|吉他|贝斯|鼓|弦乐|Lyrics\s*by|Written\s*by|Composed\s*by|Produced\s*by|Arranged\s*by|Music\s*by|Vocal|Producer|Sáng\s*tác|Trình\s*bày|Hòa\s*âm)\s*[:：]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TitleArtistStubRegex = new Regex(@"^(?:[^-—]{1,48}\s*[-—]\s*[^-—]{1,48}|.{1,64}\s+[-—]\s+.{1,64})$", RegexOptions.Compiled);
        private static readonly Regex SpeakerLabelOnlyRegex = new Regex(@"^[^:：]{1,42}\s*[:：]\s*$", RegexOptions.Compiled);

        private static bool IsCreditOrHeaderLine(string text, long timeMs, long lineDur, bool isLeading)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            string t = text.Trim();
            if (timeMs <= 30000 && CreditLineRegex.IsMatch(t)) return true;
            if (SpeakerLabelOnlyRegex.IsMatch(t)) return true;
            if (isLeading && timeMs <= 6000 && (lineDur <= 250 || TitleArtistStubRegex.IsMatch(t))) return true;
            return false;
        }

        private static void NormalizeLineWords(List<LyricWordDto> words)
        {
            if (words == null || words.Count == 0) return;
            words.Sort((a, b) => a.startMs.CompareTo(b.startMs));
            for (int i = 0; i < words.Count; i++)
            {
                if (words[i].endMs < words[i].startMs + 35)
                    words[i].endMs = words[i].startMs + 35;
                if (i + 1 < words.Count && words[i].endMs > words[i + 1].startMs + 25)
                    words[i].endMs = Math.Max(words[i].startMs + 35, words[i + 1].startMs);
            }
            words[words.Count - 1].spaceAfter = false;
        }

        private static long ParseMinSecFracMs(string minStr, string secStr, string fracStr)
        {
            int min = int.Parse(minStr);
            int sec = int.Parse(secStr);
            int ms = 0;
            if (!string.IsNullOrEmpty(fracStr))
            {
                if (fracStr.Length == 1) ms = int.Parse(fracStr) * 100;
                else if (fracStr.Length == 2) ms = int.Parse(fracStr) * 10;
                else ms = int.Parse(fracStr.Substring(0, 3));
            }
            return min * 60000L + sec * 1000L + ms;
        }

        public static List<LyricLineDto> ParseLrc(string lrc)
        {
            var rawEntries = new List<Tuple<long, string, List<LyricWordDto>>>();
            if (string.IsNullOrWhiteSpace(lrc)) return new List<LyricLineDto>();

            // Honor standard LRC [offset:±ms] header (positive = lyrics appear earlier -> subtract; negative = delay -> add)
            long headerOffsetMs = 0;
            var offMatch = Regex.Match(lrc, @"\[offset\s*:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase);
            if (offMatch.Success)
            {
                long parsed;
                if (long.TryParse(offMatch.Groups[1].Value, out parsed) && Math.Abs(parsed) <= 15000)
                    headerOffsetMs = parsed;
            }

            foreach (string rawLine in lrc.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                // Parse ALL leading [mm:ss.xx] timestamps on compressed chorus lines (e.g. [00:45.10][01:52.30]Chorus)
                var lineTimes = new List<long>();
                int pos = 0;
                while (pos < rawLine.Length)
                {
                    while (pos < rawLine.Length && char.IsWhiteSpace(rawLine[pos])) pos++;
                    var tm = LrcTagRegex.Match(rawLine, pos);
                    if (!tm.Success || tm.Index != pos) break;
                    long t = Math.Max(0, ParseMinSecFracMs(tm.Groups[1].Value, tm.Groups[2].Value, tm.Groups[3].Success ? tm.Groups[3].Value : "") - headerOffsetMs);
                    lineTimes.Add(t);
                    pos = tm.Index + tm.Length;
                }
                if (lineTimes.Count == 0) continue;

                string body = rawLine.Substring(pos).TrimStart();

                // Extract REAL Enhanced-LRC word timestamps (<00:10.00>Hello <00:10.40>world) if single-timestamp line
                List<LyricWordDto> enhWords = null;
                if (lineTimes.Count == 1)
                {
                    var wm = EnhancedWordTagRegex.Matches(body);
                    if (wm.Count >= 2)
                    {
                        enhWords = new List<LyricWordDto>();
                        for (int i = 0; i < wm.Count; i++)
                        {
                            var cur = wm[i];
                            long wStart = Math.Max(0, ParseMinSecFracMs(cur.Groups[1].Value, cur.Groups[2].Value, cur.Groups[3].Success ? cur.Groups[3].Value : "") - headerOffsetMs);
                            string rawTxt = cur.Groups[4].Value;
                            bool spaceAfter = rawTxt.EndsWith(" ") || rawTxt.EndsWith("\t");
                            string cleanTok = rawTxt.Trim();
                            if (string.IsNullOrEmpty(cleanTok)) continue;
                            enhWords.Add(new LyricWordDto { startMs = wStart, endMs = wStart + 380, text = cleanTok, spaceAfter = spaceAfter });
                        }
                        for (int i = 0; i + 1 < enhWords.Count; i++)
                        {
                            long nextS = enhWords[i + 1].startMs;
                            if (nextS > enhWords[i].startMs + 40) enhWords[i].endMs = nextS;
                        }
                        if (enhWords.Count >= 2) NormalizeLineWords(enhWords);
                        else enhWords = null;
                    }
                }

                string text = Regex.Replace(body, @"<\d{1,2}:\d{2}(?:[.:]\d{1,3})?>", "").Trim();
                foreach (long lt in lineTimes)
                {
                    rawEntries.Add(Tuple.Create(lt, text, lineTimes.Count == 1 ? enhWords : null));
                }
            }

            rawEntries.Sort((a, b) => a.Item1.CompareTo(b.Item1));

            // Turn blank timestamp lines (LRC vocal-end markers) into accurate endMs on the preceding lyric line!
            var result = new List<LyricLineDto>();
            foreach (var entry in rawEntries)
            {
                if (string.IsNullOrWhiteSpace(entry.Item2))
                {
                    if (result.Count > 0 && result[result.Count - 1].endMs == 0 && entry.Item1 > result[result.Count - 1].timeMs + 200)
                        result[result.Count - 1].endMs = entry.Item1;
                    continue;
                }
                if (result.Count > 0 && result[result.Count - 1].timeMs == entry.Item1 && string.Equals(result[result.Count - 1].text, entry.Item2, StringComparison.Ordinal))
                    continue;

                result.Add(new LyricLineDto
                {
                    timeMs = entry.Item1,
                    text = entry.Item2,
                    words = entry.Item3
                });
            }

            return result;
        }

        public static long ParseTtmlTimeMs(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return -1;
            string s = val.Trim();
            try
            {
                if (s.EndsWith("ms", StringComparison.OrdinalIgnoreCase))
                {
                    double ms;
                    if (double.TryParse(s.Substring(0, s.Length - 2), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out ms))
                        return (long)Math.Round(ms);
                }
                if (s.EndsWith("s", StringComparison.OrdinalIgnoreCase))
                {
                    double sec;
                    if (double.TryParse(s.Substring(0, s.Length - 1), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out sec))
                        return (long)Math.Round(sec * 1000.0);
                }
                string[] parts = s.Split(':');
                if (parts.Length == 3)
                {
                    double h = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                    double m = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                    double sec = double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
                    return (long)Math.Round((h * 3600.0 + m * 60.0 + sec) * 1000.0);
                }
                if (parts.Length == 2)
                {
                    double m = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                    double sec = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                    return (long)Math.Round((m * 60.0 + sec) * 1000.0);
                }
                if (parts.Length == 1)
                {
                    double sec = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                    return (long)Math.Round(sec * 1000.0);
                }
            }
            catch { }
            return -1;
        }

        private static string ExtractXmlAttr(string attrs, string name)
        {
            var m = Regex.Match(attrs ?? "", @"\b" + name + @"\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        public static List<LyricLineDto> ParseTtml(string xml)
        {
            var lines = new List<LyricLineDto>();
            if (string.IsNullOrWhiteSpace(xml)) return lines;

            var pMatches = Regex.Matches(xml, @"<p\b([^>]*)>([\s\S]*?)</p>", RegexOptions.IgnoreCase);
            foreach (Match pm in pMatches)
            {
                string pAttrs = pm.Groups[1].Value;
                string pBody = pm.Groups[2].Value;
                long lineStart = ParseTtmlTimeMs(ExtractXmlAttr(pAttrs, "begin"));
                long lineEnd = ParseTtmlTimeMs(ExtractXmlAttr(pAttrs, "end"));

                var words = new List<LyricWordDto>();
                var sMatches = Regex.Matches(pBody, @"<span\b([^>]*)>([\s\S]*?)</span>([ \t]*)", RegexOptions.IgnoreCase);
                foreach (Match sm in sMatches)
                {
                    string sAttrs = sm.Groups[1].Value;
                    // Skip translation / romanization / background-vocal secondary spans cleanly
                    if (Regex.IsMatch(sAttrs, @"x-translation|x-roman|x-bg", RegexOptions.IgnoreCase))
                        continue;

                    long wStart = ParseTtmlTimeMs(ExtractXmlAttr(sAttrs, "begin"));
                    long wEnd = ParseTtmlTimeMs(ExtractXmlAttr(sAttrs, "end"));
                    if (wStart < 0) continue;

                    string rawText = DecodeHtmlEntities(Regex.Replace(sm.Groups[2].Value, @"<[^>]+>", ""));
                    bool spaceAfter = sm.Groups[3].Value.Length > 0 || rawText.EndsWith(" ") || rawText.EndsWith("\t");
                    string tok = rawText.Trim();
                    if (string.IsNullOrEmpty(tok)) continue;

                    if (wEnd <= wStart) wEnd = wStart + 260;
                    words.Add(new LyricWordDto
                    {
                        startMs = wStart,
                        endMs = wEnd,
                        text = tok,
                        spaceAfter = spaceAfter
                    });
                }

                if (words.Count == 0) continue;
                NormalizeLineWords(words);

                var sb = new StringBuilder();
                for (int i = 0; i < words.Count; i++)
                {
                    sb.Append(words[i].text);
                    if (words[i].spaceAfter && i + 1 < words.Count) sb.Append(' ');
                }
                string fullText = sb.ToString().Trim();
                if (string.IsNullOrEmpty(fullText)) continue;

                long effStart = lineStart >= 0 ? lineStart : words[0].startMs;
                long effEnd = lineEnd > effStart ? lineEnd : words[words.Count - 1].endMs;
                if (IsCreditOrHeaderLine(fullText, effStart, effEnd - effStart, lines.Count == 0)) continue;

                lines.Add(new LyricLineDto
                {
                    timeMs = effStart,
                    endMs = effEnd,
                    text = fullText,
                    words = words
                });
            }

            lines.Sort((a, b) => a.timeMs.CompareTo(b.timeMs));
            return lines;
        }

        public static List<LyricLineDto> ParseYrc(string yrc)
        {
            var lines = new List<LyricLineDto>();
            if (string.IsNullOrWhiteSpace(yrc)) return lines;

            foreach (string rawLine in yrc.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var lm = Regex.Match(rawLine, @"^\[(\d+),(\d+)\](.*)$");
                if (!lm.Success) continue;

                long lineStart = long.Parse(lm.Groups[1].Value);
                long lineDur = long.Parse(lm.Groups[2].Value);
                string body = lm.Groups[3].Value;

                var words = new List<LyricWordDto>();
                var wm = Regex.Matches(body, @"\((\d+),(\d+),\d+\)([^\(]*)");
                foreach (Match m in wm)
                {
                    long wStart = long.Parse(m.Groups[1].Value);
                    long wDur = Math.Max(40, long.Parse(m.Groups[2].Value));
                    string rawTok = DecodeHtmlEntities(m.Groups[3].Value);
                    bool spaceAfter = rawTok.EndsWith(" ") || rawTok.EndsWith("\t");
                    string tok = rawTok.Trim();
                    if (string.IsNullOrEmpty(tok)) continue;

                    words.Add(new LyricWordDto
                    {
                        startMs = wStart,
                        endMs = wStart + wDur,
                        text = tok,
                        spaceAfter = spaceAfter
                    });
                }

                if (words.Count == 0) continue;
                NormalizeLineWords(words);

                var sb = new StringBuilder();
                for (int i = 0; i < words.Count; i++)
                {
                    sb.Append(words[i].text);
                    if (words[i].spaceAfter && i + 1 < words.Count) sb.Append(' ');
                }
                string fullText = sb.ToString().Trim();
                if (string.IsNullOrEmpty(fullText)) continue;
                if (IsCreditOrHeaderLine(fullText, lineStart, lineDur, lines.Count == 0)) continue;

                lines.Add(new LyricLineDto
                {
                    timeMs = lineStart,
                    endMs = Math.Max(lineStart + lineDur, words[words.Count - 1].endMs),
                    text = fullText,
                    words = words
                });
            }

            lines.Sort((a, b) => a.timeMs.CompareTo(b.timeMs));
            return lines;
        }

        private static readonly byte[] KrcXorKey = { 64, 71, 97, 119, 94, 50, 116, 71, 81, 54, 49, 45, 206, 210, 110, 105 };

        private static bool IsCjkChar(char ch)
        {
            return (ch >= '\u3040' && ch <= '\u30FF')
                || (ch >= '\u3400' && ch <= '\u9FFF')
                || (ch >= '\uAC00' && ch <= '\uD7AF')
                || (ch >= '\uF900' && ch <= '\uFAFF');
        }

        public static string DecodeKrcBase64(string base64Content)
        {
            if (string.IsNullOrWhiteSpace(base64Content)) return "";
            try
            {
                byte[] raw = Convert.FromBase64String(base64Content.Trim());
                if (raw.Length <= 10) return "";
                int startOff = (raw[0] == 'k' && raw[1] == 'r' && raw[2] == 'c' && raw[3] == '1') ? 4 : 0;
                int payloadLen = raw.Length - startOff;
                if (payloadLen <= 6) return "";

                byte[] dec = new byte[payloadLen];
                for (int i = 0; i < payloadLen; i++)
                    dec[i] = (byte)(raw[startOff + i] ^ KrcXorKey[i % 16]);

                // Skip 2-byte zlib header (0x78 0x9C/0xDA) and inflate via standard .NET DeflateStream
                using (var ms = new MemoryStream(dec, 2, dec.Length - 2))
                using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
                using (var sr = new StreamReader(ds, Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch { return ""; }
        }

        public static List<LyricLineDto> ParseKrc(string krc)
        {
            var lines = new List<LyricLineDto>();
            if (string.IsNullOrWhiteSpace(krc)) return lines;
            if (krc.Contains("纯音乐") || krc.Contains("没有填词")) return lines;

            long headerOffsetMs = 0;
            var offMatch = Regex.Match(krc, @"\[offset\s*:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase);
            if (offMatch.Success)
            {
                long parsed;
                if (long.TryParse(offMatch.Groups[1].Value, out parsed) && Math.Abs(parsed) <= 15000)
                    headerOffsetMs = parsed;
            }

            foreach (string rawLine in krc.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var lm = Regex.Match(rawLine, @"^\[(\d+),(\d+)\](.*)$");
                if (!lm.Success) continue;

                long lineStart = Math.Max(0, long.Parse(lm.Groups[1].Value) - headerOffsetMs);
                long lineDur = long.Parse(lm.Groups[2].Value);
                string body = lm.Groups[3].Value;

                var words = new List<LyricWordDto>();
                var wm = Regex.Matches(body, @"<(\d+),(\d+),\d+>([^<]*)");
                foreach (Match m in wm)
                {
                    long wOff = long.Parse(m.Groups[1].Value);
                    long wDur = Math.Max(20, long.Parse(m.Groups[2].Value));
                    long wStart = Math.Max(0, lineStart + wOff);
                    long wEnd = wStart + wDur;

                    string rawTok = DecodeHtmlEntities(m.Groups[3].Value);
                    bool startsWithSpace = rawTok.Length > 0 && char.IsWhiteSpace(rawTok[0]);
                    bool endsWithSpace = rawTok.Length > 0 && char.IsWhiteSpace(rawTok[rawTok.Length - 1]);
                    // Normalize Kugou/Zing OCR homoglyphs (Ϲ->C, ϲ->c, Ɗ->D, ɗ->d) without touching Cyrillic
                    string core = rawTok.Trim()
                        .Replace('\u03F9', 'C')
                        .Replace('\u03F2', 'c')
                        .Replace('\u018A', 'D')
                        .Replace('\u0257', 'd');

                    if (string.IsNullOrEmpty(core))
                    {
                        if (words.Count > 0) words[words.Count - 1].spaceAfter = true;
                        continue;
                    }

                    // Merge contiguous non-CJK sub-character tokens (critical for Vietnamese diacritics in Kugou KRC,
                    // e.g. <472,49,0>t<521,50,0>ừ<571,149,0>ng  -> single clean word "từng" [472..720]!)
                    if (words.Count > 0 && !words[words.Count - 1].spaceAfter && !startsWithSpace)
                    {
                        var prev = words[words.Count - 1];
                        char prevEnd = prev.text[prev.text.Length - 1];
                        char nextStart = core[0];
                        if (!IsCjkChar(prevEnd) && !IsCjkChar(nextStart))
                        {
                            prev.text += core;
                            prev.endMs = Math.Max(prev.endMs, wEnd);
                            prev.spaceAfter = endsWithSpace;
                            continue;
                        }
                    }

                    words.Add(new LyricWordDto
                    {
                        startMs = wStart,
                        endMs = wEnd,
                        text = core,
                        spaceAfter = endsWithSpace
                    });
                }

                if (words.Count == 0) continue;
                NormalizeLineWords(words);

                var sb = new StringBuilder();
                for (int i = 0; i < words.Count; i++)
                {
                    sb.Append(words[i].text);
                    if (words[i].spaceAfter && i + 1 < words.Count) sb.Append(' ');
                }
                string fullText = sb.ToString().Trim();
                if (string.IsNullOrEmpty(fullText)) continue;
                if (IsCreditOrHeaderLine(fullText, lineStart, lineDur, lines.Count == 0)) continue;

                lines.Add(new LyricLineDto
                {
                    timeMs = lineStart,
                    endMs = Math.Max(lineStart + lineDur, words[words.Count - 1].endMs),
                    text = fullText,
                    words = words
                });
            }

            lines.Sort((a, b) => a.timeMs.CompareTo(b.timeMs));
            return lines;
        }

        private List<Tuple<string, List<LyricLineDto>, string, bool, string>> TryKugouKrcCandidates(string queryTitle, string expectedTitle, string primaryArtist, long durationMs, bool allowStretch)
        {
            var outList = new List<Tuple<string, List<LyricLineDto>, string, bool, string>>();
            try
            {
                string q = Uri.EscapeDataString((queryTitle + " " + primaryArtist).Trim());
                string searchJson = HttpGet("http://mobilecdn.kugou.com/api/v3/search/song?format=json&keyword=" + q + "&page=1&pagesize=6", 3200);
                var root = JsonUtil.DeserializeDict(searchJson);
                var data = root != null && root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                var info = data != null && data.ContainsKey("info") ? data["info"] as System.Collections.ArrayList : null;
                if (info == null || info.Count == 0) return outList;

                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;
                var matchedSongs = new List<Tuple<string, double, double>>(); // hash, durSec, durDiff

                foreach (object obj in info)
                {
                    var s = obj as Dictionary<string, object>;
                    if (s == null) continue;
                    string sTitle = s.ContainsKey("songname") ? Convert.ToString(s["songname"]) : "";
                    string sArtist = s.ContainsKey("singername") ? Convert.ToString(s["singername"]) : "";
                    double sDurSec = s.ContainsKey("duration") && s["duration"] != null ? Convert.ToDouble(s["duration"]) : 0;
                    string hash = s.ContainsKey("hash") ? Convert.ToString(s["hash"]) : "";
                    if (string.IsNullOrEmpty(hash)) continue;

                    if (!IsStrictProviderMatch(sTitle, sArtist, expectedTitle, primaryArtist, sDurSec, expectedSec, allowStretch))
                        continue;

                    double diff = expectedSec > 0 && sDurSec > 0 ? Math.Abs(sDurSec - expectedSec) : 0;
                    matchedSongs.Add(Tuple.Create(hash, sDurSec, diff));
                }

                if (matchedSongs.Count == 0) return outList;

                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var dlTasks = new List<Task<Tuple<string, List<LyricLineDto>, string, bool, string>>>();
                // Stable sort by closest duration while preserving search relevance order
                foreach (var song in matchedSongs.OrderBy(x => x.Item3).Take(2))
                {
                    try
                    {
                        long krcDurMs = song.Item2 > 0 ? (long)Math.Round(song.Item2 * 1000.0) : durationMs;
                        string krcSearchUrl = "http://krcs.kugou.com/search?ver=1&man=yes&client=mobi&keyword=" + q
                            + "&duration=" + krcDurMs + "&hash=" + Uri.EscapeDataString(song.Item1);
                        string krcSearchJson = HttpGet(krcSearchUrl, 2400);
                        var ksRoot = JsonUtil.DeserializeDict(krcSearchJson);
                        var cands = ksRoot != null && ksRoot.ContainsKey("candidates") ? ksRoot["candidates"] as System.Collections.ArrayList : null;
                        if (cands == null || cands.Count == 0) continue;

                        var ranked = new List<Tuple<string, string, int>>();
                        foreach (object obj in cands)
                        {
                            var c = obj as Dictionary<string, object>;
                            if (c == null) continue;
                            string id = c.ContainsKey("id") ? Convert.ToString(c["id"]) : "";
                            string key = c.ContainsKey("accesskey") ? Convert.ToString(c["accesskey"]) : "";
                            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(key) || !seenIds.Add(id)) continue;
                            int score = c.ContainsKey("score") && c["score"] != null ? Convert.ToInt32(c["score"]) : 0;
                            ranked.Add(Tuple.Create(id, key, score));
                        }
                        ranked.Sort((a, b) => b.Item3.CompareTo(a.Item3));

                        double songDurSec = song.Item2;
                        foreach (var rc in ranked.Take(2))
                        {
                            string cid = rc.Item1, ckey = rc.Item2;
                            dlTasks.Add(Task.Run(() =>
                            {
                                try
                                {
                                    string dlJson = HttpGet("http://lyrics.kugou.com/download?ver=1&client=pc&id=" + Uri.EscapeDataString(cid)
                                        + "&accesskey=" + Uri.EscapeDataString(ckey) + "&fmt=krc&charset=utf8", 2400);
                                    var dlRoot = JsonUtil.DeserializeDict(dlJson);
                                    string b64 = dlRoot != null && dlRoot.ContainsKey("content") ? Convert.ToString(dlRoot["content"]) : "";
                                    if (string.IsNullOrEmpty(b64)) return null;

                                    string krcText = DecodeKrcBase64(b64);
                                    var parsed = ParseKrc(krcText);
                                    if (parsed.Count < 4 || !HasRealWordTimestamps(parsed)) return null;

                                    if (allowStretch && durationMs > 15000 && songDurSec > 15)
                                        ScaleLyricsTiming(parsed, (durationMs / 1000.0) / songDurSec);

                                    return Tuple.Create("synced", parsed, string.Join("\n", parsed.Select(l => l.text)), true, "krc");
                                }
                                catch { return null; }
                            }));
                        }
                        if (dlTasks.Count >= 2) break;
                    }
                    catch { }
                }

                if (dlTasks.Count > 0)
                {
                    try { Task.WaitAll(dlTasks.ToArray(), 2600); } catch { }
                    foreach (var dt in dlTasks)
                    {
                        if (dt.IsCompleted && dt.Result != null) outList.Add(dt.Result);
                    }
                }
            }
            catch { }
            return outList;
        }

        private List<Tuple<string, List<LyricLineDto>, string, bool, string>> TryNetEaseWordCandidates(string queryTitle, string expectedTitle, string primaryArtist, long durationMs, bool allowStretch)
        {
            var ncmList = new List<Tuple<string, List<LyricLineDto>, string, bool, string>>();
            try
            {
                string q = Uri.EscapeDataString((queryTitle + " " + primaryArtist).Trim());
                string json = HttpGet("https://music.163.com/api/search/get?s=" + q + "&type=1&limit=8", 2800, "https://music.163.com/");
                var root = JsonUtil.DeserializeDict(json);
                var result = root != null && root.ContainsKey("result") ? root["result"] as Dictionary<string, object> : null;
                var songs = result != null && result.ContainsKey("songs") ? result["songs"] as System.Collections.ArrayList : null;
                if (songs == null || songs.Count == 0) return ncmList;

                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;
                var matchedSongs = new List<Tuple<string, double, double>>(); // sid, durSec, durDiff

                foreach (object obj in songs)
                {
                    var s = obj as Dictionary<string, object>;
                    if (s == null) continue;
                    string sTitle = s.ContainsKey("name") ? Convert.ToString(s["name"]) : "";
                    double sDurSec = s.ContainsKey("duration") && s["duration"] != null ? Convert.ToDouble(s["duration"]) / 1000.0 : 0;
                    var artists = s.ContainsKey("artists") ? s["artists"] as System.Collections.ArrayList : null;
                    string sArtist = "";
                    if (artists != null && artists.Count > 0)
                    {
                        var names = new List<string>();
                        foreach (object ao in artists)
                        {
                            var ad = ao as Dictionary<string, object>;
                            if (ad != null && ad.ContainsKey("name")) names.Add(Convert.ToString(ad["name"]));
                        }
                        sArtist = string.Join(", ", names);
                    }

                    if (!IsStrictProviderMatch(sTitle, sArtist, expectedTitle, primaryArtist, sDurSec, expectedSec, allowStretch))
                        continue;

                    string sid = s.ContainsKey("id") ? Convert.ToString(s["id"]) : "";
                    if (string.IsNullOrEmpty(sid)) continue;
                    double diff = expectedSec > 0 && sDurSec > 0 ? Math.Abs(sDurSec - expectedSec) : 0;
                    matchedSongs.Add(Tuple.Create(sid, sDurSec, diff));
                }

                if (matchedSongs.Count == 0) return ncmList;

                // Stable sort (OrderBy preserves NetEase relevance order on tied durations!) + inspect top 4 IDs in parallel
                var subTasks = new List<Task<Tuple<string, List<LyricLineDto>, string, bool, string>>>();
                foreach (var ms in matchedSongs.OrderBy(x => x.Item3).Take(4))
                {
                    string sid = ms.Item1;
                    double durSec = ms.Item2;

                    subTasks.Add(Task.Run(() =>
                    {
                        try
                        {
                            string xml = HttpGet("https://raw.githubusercontent.com/Steve-xmh/amll-ttml-db/main/ncm-lyrics/" + sid + ".ttml", 2400);
                            var parsed = ParseTtml(xml);
                            if (!HasRealWordTimestamps(parsed)) return null;
                            if (allowStretch && durationMs > 15000 && durSec > 15)
                                ScaleLyricsTiming(parsed, (durationMs / 1000.0) / durSec);
                            return Tuple.Create("synced", parsed, string.Join("\n", parsed.Select(l => l.text)), true, "ttml");
                        }
                        catch { return null; }
                    }));

                    subTasks.Add(Task.Run(() =>
                    {
                        try
                        {
                            string lrcJson = HttpGet("https://music.163.com/api/song/lyric?id=" + sid + "&lv=1&yv=1&tv=-1", 2600, "https://music.163.com/");
                            var lrcRoot = JsonUtil.DeserializeDict(lrcJson);
                            var yrcObj = lrcRoot != null && lrcRoot.ContainsKey("yrc") ? lrcRoot["yrc"] as Dictionary<string, object> : null;
                            string rawYrc = yrcObj != null && yrcObj.ContainsKey("lyric") ? Convert.ToString(yrcObj["lyric"]) : "";
                            var parsed = ParseYrc(rawYrc);
                            if (!HasRealWordTimestamps(parsed)) return null;
                            if (allowStretch && durationMs > 15000 && durSec > 15)
                                ScaleLyricsTiming(parsed, (durationMs / 1000.0) / durSec);
                            return Tuple.Create("synced", parsed, string.Join("\n", parsed.Select(l => l.text)), true, "yrc");
                        }
                        catch { return null; }
                    }));
                }

                try { Task.WaitAll(subTasks.ToArray(), 2900); } catch { }
                foreach (var st in subTasks)
                {
                    if (st.IsCompleted && st.Result != null) ncmList.Add(st.Result);
                }
            }
            catch { }
            return ncmList;
        }

        private static string DecodeHtmlEntities(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&apos;", "'")
                    .Replace("&#39;", "'")
                    .Replace("&quot;", "\"")
                    .Replace("&amp;", "&")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">");
        }

        private static bool IsStrictProviderMatch(string candTitle, string candArtist, string expectedTitle, string expectedArtist, double candSec, double expectedSec, bool allowStretch)
        {
            string expCore = CleanTitle(expectedTitle);
            string nt = Norm(expCore);
            string na = Norm(expectedArtist);
            if (string.IsNullOrEmpty(nt) || string.IsNullOrEmpty(na)) return false;

            if (HasMismatchedVariantTag(candTitle, expectedTitle, allowTempoStretch: allowStretch)) return false;

            string ct = CleanTitle(candTitle);
            string it = Norm(ct);
            bool titleOk = it == nt || Norm(candTitle) == Norm(expectedTitle) || TokenOverlap(ct, expCore) >= 0.78;
            if (!titleOk) return false;

            if (!ArtistListMatches(candArtist, expectedArtist)) return false;

            if (expectedSec > 15 && candSec > 15)
            {
                double diff = Math.Abs(candSec - expectedSec);
                double ratio = expectedSec / candSec;
                if (allowStretch)
                {
                    if (ratio < 0.70 || ratio > 1.45) return false;
                }
                else
                {
                    if (diff > 14) return false;
                }
            }
            return true;
        }

        private static Tuple<string, List<LyricLineDto>, string> FinalizeExternalLrc(string rawLrc, double candSec, long targetDurationMs, bool allowStretch)
        {
            if (string.IsNullOrWhiteSpace(rawLrc)) return null;
            string decoded = DecodeHtmlEntities(rawLrc);

            // Detect NetEase / QQ Music pure-instrumental notice stubs so we NEVER show Chinese notices as lyrics!
            if (decoded.Contains("纯音乐") || decoded.Contains("没有填词"))
                return Tuple.Create("instrumental", new List<LyricLineDto>(), "");

            var lines = ParseLrc(decoded);
            if (lines.Count == 0) return null;

            // Strip leading producer/composer credit lines & standalone speaker headers
            var cleaned = new List<LyricLineDto>();
            foreach (var ln in lines)
            {
                string tx = (ln.text ?? "").Trim();
                if (string.IsNullOrEmpty(tx)) continue;
                if (IsCreditOrHeaderLine(tx, ln.timeMs, ln.endMs > ln.timeMs ? (ln.endMs - ln.timeMs) : 500, cleaned.Count == 0))
                    continue;
                cleaned.Add(ln);
            }
            if (cleaned.Count < 3) return null;

            if (allowStretch && targetDurationMs > 15000 && candSec > 15)
            {
                double ratio = (targetDurationMs / 1000.0) / candSec;
                if (ratio < 0.70 || ratio > 1.45) return null;
                ScaleLyricsTiming(cleaned, ratio);
            }

            // Physical duration overshoot & extreme truncation guard on external LRC fallback too!
            if (targetDurationMs > 30000)
            {
                long lastStart = cleaned[cleaned.Count - 1].timeMs;
                long lastEnd = Math.Max(lastStart, cleaned[cleaned.Count - 1].endMs);
                if (lastStart > targetDurationMs + 5000) return null;
                if (targetDurationMs >= 150000 && ((double)lastEnd / targetDurationMs) < 0.62 && (targetDurationMs - lastEnd) > 105000)
                    return null;
            }

            string plain = string.Join("\n", cleaned.Select(l => l.text));
            return Tuple.Create("synced", cleaned, plain);
        }

        private Tuple<string, List<LyricLineDto>, string> TryNetEaseLyrics(string queryTitle, string expectedTitle, string primaryArtist, long durationMs, bool allowStretch)
        {
            try
            {
                string q = Uri.EscapeDataString((queryTitle + " " + primaryArtist).Trim());
                string json = HttpGet("https://music.163.com/api/search/get?s=" + q + "&type=1&limit=6", 4200, "https://music.163.com/");
                var root = JsonUtil.DeserializeDict(json);
                var result = root != null && root.ContainsKey("result") ? root["result"] as Dictionary<string, object> : null;
                var songs = result != null && result.ContainsKey("songs") ? result["songs"] as System.Collections.ArrayList : null;
                if (songs == null || songs.Count == 0) return null;

                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;
                foreach (object obj in songs)
                {
                    var s = obj as Dictionary<string, object>;
                    if (s == null) continue;
                    string sTitle = s.ContainsKey("name") ? Convert.ToString(s["name"]) : "";
                    double sDurSec = s.ContainsKey("duration") && s["duration"] != null ? Convert.ToDouble(s["duration"]) / 1000.0 : 0;
                    var artists = s.ContainsKey("artists") ? s["artists"] as System.Collections.ArrayList : null;
                    string sArtist = "";
                    if (artists != null && artists.Count > 0)
                    {
                        var names = new List<string>();
                        foreach (object ao in artists)
                        {
                            var ad = ao as Dictionary<string, object>;
                            if (ad != null && ad.ContainsKey("name")) names.Add(Convert.ToString(ad["name"]));
                        }
                        sArtist = string.Join(", ", names);
                    }

                    if (!IsStrictProviderMatch(sTitle, sArtist, expectedTitle, primaryArtist, sDurSec, expectedSec, allowStretch))
                        continue;

                    string sid = s.ContainsKey("id") ? Convert.ToString(s["id"]) : "";
                    if (string.IsNullOrEmpty(sid)) continue;

                    string lrcJson = HttpGet("https://music.163.com/api/song/lyric?id=" + sid + "&lv=1&tv=-1", 4000, "https://music.163.com/");
                    var lrcRoot = JsonUtil.DeserializeDict(lrcJson);
                    var lrcObj = lrcRoot != null && lrcRoot.ContainsKey("lrc") ? lrcRoot["lrc"] as Dictionary<string, object> : null;
                    string rawLrc = lrcObj != null && lrcObj.ContainsKey("lyric") ? Convert.ToString(lrcObj["lyric"]) : "";
                    var parsed = FinalizeExternalLrc(rawLrc, sDurSec, durationMs, allowStretch);
                    if (parsed != null) return parsed;
                }
            }
            catch { }
            return null;
        }

        private Tuple<string, List<LyricLineDto>, string> TryQqMusicLyrics(string queryTitle, string expectedTitle, string primaryArtist, long durationMs, bool allowStretch)
        {
            try
            {
                string q = Uri.EscapeDataString((queryTitle + " " + primaryArtist).Trim());
                string json = HttpGet("https://c.y.qq.com/soso/fcgi-bin/client_search_cp?w=" + q + "&format=json&n=6", 4200, "https://y.qq.com/");
                var root = JsonUtil.DeserializeDict(json);
                var data = root != null && root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                var song = data != null && data.ContainsKey("song") ? data["song"] as Dictionary<string, object> : null;
                var list = song != null && song.ContainsKey("list") ? song["list"] as System.Collections.ArrayList : null;
                if (list == null || list.Count == 0) return null;

                double expectedSec = durationMs > 5000 ? durationMs / 1000.0 : 0;
                foreach (object obj in list)
                {
                    var s = obj as Dictionary<string, object>;
                    if (s == null) continue;
                    string sTitle = s.ContainsKey("songname") ? Convert.ToString(s["songname"]) : "";
                    double sDurSec = s.ContainsKey("interval") && s["interval"] != null ? Convert.ToDouble(s["interval"]) : 0;
                    var singers = s.ContainsKey("singer") ? s["singer"] as System.Collections.ArrayList : null;
                    string sArtist = "";
                    if (singers != null && singers.Count > 0)
                    {
                        var names = new List<string>();
                        foreach (object so in singers)
                        {
                            var sd = so as Dictionary<string, object>;
                            if (sd != null && sd.ContainsKey("name")) names.Add(Convert.ToString(sd["name"]));
                        }
                        sArtist = string.Join(", ", names);
                    }

                    if (!IsStrictProviderMatch(sTitle, sArtist, expectedTitle, primaryArtist, sDurSec, expectedSec, allowStretch))
                        continue;

                    string mid = s.ContainsKey("songmid") ? Convert.ToString(s["songmid"]) : "";
                    if (string.IsNullOrEmpty(mid)) continue;

                    string lrcJson = HttpGet("https://c.y.qq.com/lyric/fcgi-bin/fcg_query_lyric_new.fcg?songmid=" + Uri.EscapeDataString(mid) + "&format=json&nobase64=1", 4000, "https://y.qq.com/");
                    var lrcRoot = JsonUtil.DeserializeDict(lrcJson);
                    string rawLrc = lrcRoot != null && lrcRoot.ContainsKey("lyric") ? Convert.ToString(lrcRoot["lyric"]) : "";
                    var parsed = FinalizeExternalLrc(rawLrc, sDurSec, durationMs, allowStretch);
                    if (parsed != null) return parsed;
                }
            }
            catch { }
            return null;
        }

        private Tuple<string, string> FetchMusicVideoAndArt(string title, string artist)
        {
            string mvUrl = "";
            string artUrl = "";
            string cleanTitle = CleanTitle(title);
            string primaryArtist = CleanArtist(artist);
            string nt = Norm(cleanTitle);
            string na = Norm(primaryArtist);

            // 1. Official 1080p Music Video via iTunes Search — STRICT Artist + Title verification!
            //    NEVER match a random artist's music video just because a slowed/indie song shares a title!
            if (!string.IsNullOrEmpty(nt) && !string.IsNullOrEmpty(na))
            {
                try
                {
                    string q = Uri.EscapeDataString((cleanTitle + " " + primaryArtist).Trim());
                    string json = HttpGet("https://itunes.apple.com/search?term=" + q + "&entity=musicVideo&limit=10", 5000);
                    var root = JsonUtil.DeserializeDict(json);
                    var results = root.ContainsKey("results") ? root["results"] as System.Collections.ArrayList : null;

                    if (results != null)
                    {
                        int bestScore = 0;
                        foreach (object obj in results)
                        {
                            var item = obj as Dictionary<string, object>;
                            if (item == null) continue;
                            string preview = item.ContainsKey("previewUrl") ? Convert.ToString(item["previewUrl"]) : "";
                            if (string.IsNullOrWhiteSpace(preview)) continue;

                            string rawTitle = item.ContainsKey("trackName") ? Convert.ToString(item["trackName"]) : "";
                            string rawArtist = item.ContainsKey("artistName") ? Convert.ToString(item["artistName"]) : "";
                            string it = Norm(CleanTitle(rawTitle));
                            string ia = Norm(CleanArtist(rawArtist));

                            bool titleExact = it == nt || Norm(rawTitle) == nt;
                            double titleOverlap = TokenOverlap(CleanTitle(rawTitle), cleanTitle);
                            bool titleGood = titleExact || titleOverlap >= 0.75;

                            bool artistExact = ia == na || Norm(rawArtist) == na;
                            double artistOverlap = TokenOverlap(rawArtist, primaryArtist);
                            bool artistGood = artistExact || artistOverlap >= 0.65 || (na.Length >= 4 && (ia.Contains(na) || na.Contains(ia)));

                            if (!(titleGood && artistGood)) continue;

                            int score = (titleExact ? 60 : 40) + (artistExact ? 60 : 40);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                mvUrl = preview;
                                string a100 = item.ContainsKey("artworkUrl100") ? Convert.ToString(item["artworkUrl100"]) : "";
                                if (!string.IsNullOrWhiteSpace(a100))
                                    artUrl = a100.Replace("100x100bb", "1200x1200bb");
                            }
                        }
                    }
                }
                catch { }
            }

            // 2. High-res fallback artwork ONLY when Artist + Title match strictly
            if (string.IsNullOrEmpty(artUrl) && !string.IsNullOrEmpty(nt) && !string.IsNullOrEmpty(na))
            {
                try
                {
                    string q = Uri.EscapeDataString((cleanTitle + " " + primaryArtist).Trim());
                    string json = HttpGet("https://api.deezer.com/search?q=" + q + "&limit=5", 4200);
                    var root = JsonUtil.DeserializeDict(json);
                    var data = root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;
                    if (data != null && data.Count > 0)
                    {
                        foreach (object obj in data)
                        {
                            var item = obj as Dictionary<string, object>;
                            if (item == null) continue;
                            var artistDict = item.ContainsKey("artist") ? item["artist"] as Dictionary<string, object> : null;
                            string rArtist = artistDict != null && artistDict.ContainsKey("name") ? Convert.ToString(artistDict["name"]) : "";
                            string rTitle = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                            if (TokenOverlap(CleanTitle(rTitle), cleanTitle) < 0.65) continue;
                            if (Norm(CleanArtist(rArtist)) != na && TokenOverlap(rArtist, primaryArtist) < 0.6) continue;

                            var albumDict = item.ContainsKey("album") ? item["album"] as Dictionary<string, object> : null;
                            string xl = albumDict != null && albumDict.ContainsKey("cover_xl") ? Convert.ToString(albumDict["cover_xl"]) : "";
                            if (!string.IsNullOrWhiteSpace(xl))
                            {
                                artUrl = xl;
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            return Tuple.Create(mvUrl, artUrl);
        }

        public Task<SearchResponseDto> SearchAsync(string query)
        {
            return Task.Run(() => Search(query));
        }

        public SearchResponseDto Search(string query)
        {
            var resp = new SearchResponseDto { query = query ?? "" };
            if (string.IsNullOrWhiteSpace(query)) return resp;

            string q = Uri.EscapeDataString(query.Trim());

            // Fetch Tracks + Playlists in parallel for snappy Spotify-like Discovery Hub!
            var plTask = Task.Run(() => SearchDeezerPlaylists(query, 8));
            var trackTask = Task.Run(() => SearchTracksAndArtists(query, q));
            Task.WaitAll(new Task[] { trackTask, plTask }, 6200);

            if (trackTask.IsCompleted && trackTask.Result != null)
            {
                resp.tracks = trackTask.Result.Item1;
                resp.artists = trackTask.Result.Item2;
            }
            if (plTask.IsCompleted && plTask.Result != null)
            {
                resp.playlists = plTask.Result;
            }

            return resp;
        }

        private Tuple<List<SearchTrackDto>, List<SearchArtistDto>> SearchTracksAndArtists(string query, string escapedQ)
        {
            var tracks = new List<SearchTrackDto>();
            var artists = new List<SearchArtistDto>();

            try
            {
                string json = HttpGet("https://api.deezer.com/search?q=" + escapedQ + "&limit=14", 5200);
                var root = JsonUtil.DeserializeDict(json);
                var data = root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;

                var seenArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (data != null && data.Count > 0)
                {
                    foreach (object obj in data)
                    {
                        var item = obj as Dictionary<string, object>;
                        if (item == null) continue;
                        var artistDict = item.ContainsKey("artist") ? item["artist"] as Dictionary<string, object> : null;
                        var albumDict = item.ContainsKey("album") ? item["album"] as Dictionary<string, object> : null;

                        string tTitle = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                        string tArtist = artistDict != null && artistDict.ContainsKey("name") ? Convert.ToString(artistDict["name"]) : "";
                        string tArtistId = artistDict != null && artistDict.ContainsKey("id") ? Convert.ToString(artistDict["id"]) : "";
                        string tAlbum = albumDict != null && albumDict.ContainsKey("title") ? Convert.ToString(albumDict["title"]) : "";
                        string art = albumDict != null && albumDict.ContainsKey("cover_big")
                            ? Convert.ToString(albumDict["cover_big"])
                            : (albumDict != null && albumDict.ContainsKey("cover_medium") ? Convert.ToString(albumDict["cover_medium"]) : "");
                        string preview = item.ContainsKey("preview") ? Convert.ToString(item["preview"]) : "";
                        long durSec = item.ContainsKey("duration") ? Convert.ToInt64(item["duration"]) : 0;

                        tracks.Add(new SearchTrackDto
                        {
                            id = Convert.ToString(item.ContainsKey("id") ? item["id"] : Guid.NewGuid().ToString("N")),
                            title = tTitle,
                            artist = tArtist,
                            album = tAlbum,
                            artworkUrl = art,
                            previewUrl = preview,
                            durationMs = durSec * 1000L,
                            spotifyQuery = (tTitle + " " + tArtist).Trim()
                        });

                        if (!string.IsNullOrWhiteSpace(tArtist) && seenArtists.Add(tArtist) && artists.Count < 8)
                        {
                            string artistImg = artistDict != null && artistDict.ContainsKey("picture_medium")
                                ? Convert.ToString(artistDict["picture_medium"])
                                : art;
                            artists.Add(new SearchArtistDto
                            {
                                id = tArtistId,
                                name = tArtist,
                                imageUrl = artistImg,
                                genre = "Artist"
                            });
                        }
                    }
                    return Tuple.Create(tracks, artists);
                }
            }
            catch { }

            // Fallback to iTunes Search API
            try
            {
                string json = HttpGet("https://itunes.apple.com/search?term=" + escapedQ + "&entity=song&limit=12", 5200);
                var root = JsonUtil.DeserializeDict(json);
                var results = root.ContainsKey("results") ? root["results"] as System.Collections.ArrayList : null;
                var seenArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (results != null)
                {
                    foreach (object obj in results)
                    {
                        var item = obj as Dictionary<string, object>;
                        if (item == null) continue;
                        string tTitle = item.ContainsKey("trackName") ? Convert.ToString(item["trackName"]) : "";
                        string tArtist = item.ContainsKey("artistName") ? Convert.ToString(item["artistName"]) : "";
                        string tAlbum = item.ContainsKey("collectionName") ? Convert.ToString(item["collectionName"]) : "";
                        string art100 = item.ContainsKey("artworkUrl100") ? Convert.ToString(item["artworkUrl100"]) : "";
                        string art = string.IsNullOrEmpty(art100) ? "" : art100.Replace("100x100bb", "512x512bb");
                        string preview = item.ContainsKey("previewUrl") ? Convert.ToString(item["previewUrl"]) : "";
                        long durMs = item.ContainsKey("trackTimeMillis") ? Convert.ToInt64(item["trackTimeMillis"]) : 0;

                        tracks.Add(new SearchTrackDto
                        {
                            id = Convert.ToString(item.ContainsKey("trackId") ? item["trackId"] : Guid.NewGuid().ToString("N")),
                            title = tTitle,
                            artist = tArtist,
                            album = tAlbum,
                            artworkUrl = art,
                            previewUrl = preview,
                            durationMs = durMs,
                            spotifyQuery = (tTitle + " " + tArtist).Trim()
                        });

                        if (!string.IsNullOrWhiteSpace(tArtist) && seenArtists.Add(tArtist) && artists.Count < 6)
                        {
                            artists.Add(new SearchArtistDto
                            {
                                id = "",
                                name = tArtist,
                                imageUrl = art,
                                genre = item.ContainsKey("primaryGenreName") ? Convert.ToString(item["primaryGenreName"]) : "Artist"
                            });
                        }
                    }
                }
            }
            catch { }

            return Tuple.Create(tracks, artists);
        }

        public List<SearchPlaylistDto> SearchDeezerPlaylists(string query, int limit = 10)
        {
            var list = new List<SearchPlaylistDto>();
            if (string.IsNullOrWhiteSpace(query)) return list;
            try
            {
                string q = Uri.EscapeDataString(query.Trim());
                string json = HttpGet("https://api.deezer.com/search/playlist?q=" + q + "&limit=" + limit, 4800);
                var root = JsonUtil.DeserializeDict(json);
                var data = root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;
                if (data == null) return list;

                foreach (object obj in data)
                {
                    var item = obj as Dictionary<string, object>;
                    if (item == null) continue;
                    string id = item.ContainsKey("id") ? Convert.ToString(item["id"]) : "";
                    string title = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) continue;

                    int nb = item.ContainsKey("nb_tracks") && item["nb_tracks"] != null ? Convert.ToInt32(item["nb_tracks"]) : 0;
                    if (nb < 2) continue;

                    var user = item.ContainsKey("user") ? item["user"] as Dictionary<string, object> : null;
                    string creator = user != null && user.ContainsKey("name") ? Convert.ToString(user["name"]) : "Curated";
                    string art = item.ContainsKey("picture_big") ? Convert.ToString(item["picture_big"])
                        : (item.ContainsKey("picture_medium") ? Convert.ToString(item["picture_medium"]) : "");

                    list.Add(new SearchPlaylistDto
                    {
                        id = id,
                        title = title,
                        creator = creator,
                        artworkUrl = art,
                        trackCount = nb,
                        source = "deezer"
                    });
                }
            }
            catch { }
            return list;
        }

        public PlaylistDetailDto GetDeezerPlaylistDetail(string playlistId, string fallbackTitle = "", string fallbackCreator = "", string fallbackArt = "")
        {
            var detail = new PlaylistDetailDto
            {
                id = playlistId ?? "",
                title = fallbackTitle ?? "Playlist",
                creator = fallbackCreator ?? "Curated",
                artworkUrl = fallbackArt ?? "",
                source = "deezer"
            };
            if (string.IsNullOrWhiteSpace(playlistId)) return detail;

            try
            {
                string json = HttpGet("https://api.deezer.com/playlist/" + Uri.EscapeDataString(playlistId) + "/tracks?limit=32", 5500);
                var root = JsonUtil.DeserializeDict(json);
                var data = root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;
                if (data == null) return detail;

                foreach (object obj in data)
                {
                    var item = obj as Dictionary<string, object>;
                    if (item == null) continue;
                    var artistDict = item.ContainsKey("artist") ? item["artist"] as Dictionary<string, object> : null;
                    var albumDict = item.ContainsKey("album") ? item["album"] as Dictionary<string, object> : null;
                    string tTitle = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                    string tArtist = artistDict != null && artistDict.ContainsKey("name") ? Convert.ToString(artistDict["name"]) : "";
                    if (string.IsNullOrWhiteSpace(tTitle)) continue;

                    string tAlbum = albumDict != null && albumDict.ContainsKey("title") ? Convert.ToString(albumDict["title"]) : "";
                    string art = albumDict != null && albumDict.ContainsKey("cover_big")
                        ? Convert.ToString(albumDict["cover_big"])
                        : (albumDict != null && albumDict.ContainsKey("cover_medium") ? Convert.ToString(albumDict["cover_medium"]) : fallbackArt);
                    long durSec = item.ContainsKey("duration") && item["duration"] != null ? Convert.ToInt64(item["duration"]) : 0;

                    detail.tracks.Add(new SearchTrackDto
                    {
                        id = Convert.ToString(item.ContainsKey("id") ? item["id"] : Guid.NewGuid().ToString("N")),
                        title = tTitle,
                        artist = tArtist,
                        album = tAlbum,
                        artworkUrl = art,
                        durationMs = durSec * 1000L,
                        spotifyQuery = (tTitle + " " + tArtist).Trim()
                    });
                }
            }
            catch { }
            return detail;
        }

        public PlaylistDetailDto GetArtistTopTracksDetail(string artistId, string artistName, string artistImg = "")
        {
            var detail = new PlaylistDetailDto
            {
                id = "artist_" + (artistId ?? ""),
                title = artistName ?? "Artist",
                creator = "Top Tracks",
                artworkUrl = artistImg ?? "",
                source = "artist"
            };

            try
            {
                if (!string.IsNullOrWhiteSpace(artistId))
                {
                    string json = HttpGet("https://api.deezer.com/artist/" + Uri.EscapeDataString(artistId) + "/top?limit=20", 5000);
                    var root = JsonUtil.DeserializeDict(json);
                    var data = root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;
                    if (data != null && data.Count > 0)
                    {
                        foreach (object obj in data)
                        {
                            var item = obj as Dictionary<string, object>;
                            if (item == null) continue;
                            var artistDict = item.ContainsKey("artist") ? item["artist"] as Dictionary<string, object> : null;
                            var albumDict = item.ContainsKey("album") ? item["album"] as Dictionary<string, object> : null;
                            string tTitle = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                            string tArtist = artistDict != null && artistDict.ContainsKey("name") ? Convert.ToString(artistDict["name"]) : artistName;
                            string art = albumDict != null && albumDict.ContainsKey("cover_big")
                                ? Convert.ToString(albumDict["cover_big"])
                                : (albumDict != null && albumDict.ContainsKey("cover_medium") ? Convert.ToString(albumDict["cover_medium"]) : artistImg);
                            long durSec = item.ContainsKey("duration") && item["duration"] != null ? Convert.ToInt64(item["duration"]) : 0;

                            detail.tracks.Add(new SearchTrackDto
                            {
                                id = Convert.ToString(item.ContainsKey("id") ? item["id"] : Guid.NewGuid().ToString("N")),
                                title = tTitle,
                                artist = tArtist,
                                artworkUrl = art,
                                durationMs = durSec * 1000L,
                                spotifyQuery = (tTitle + " " + tArtist).Trim()
                            });
                        }
                        return detail;
                    }
                }

                // Fallback: search tracks by artist name
                var sr = Search(artistName);
                detail.tracks = sr.tracks;
            }
            catch { }
            return detail;
        }

        /// <summary>
        /// Resolves a user-entered Spotify Playlist URL/URI (via official public Spotify oEmbed)
        /// OR a personal Spotify playlist name (e.g. "Liked Songs", "Chill Night") into a saved 1-click playlist card!
        /// </summary>
        public SearchPlaylistDto ResolveSavedSpotifyPlaylist(string input)
        {
            string raw = (input ?? "").Trim();
            if (string.IsNullOrEmpty(raw)) return null;

            string spotifyUri = "";
            string spotifyWebUrl = "";

            var urlMatch = Regex.Match(raw, @"open\.spotify\.com/playlist/([A-Za-z0-9]+)", RegexOptions.IgnoreCase);
            var uriMatch = Regex.Match(raw, @"spotify:playlist:([A-Za-z0-9]+)", RegexOptions.IgnoreCase);

            if (urlMatch.Success)
            {
                string id = urlMatch.Groups[1].Value;
                spotifyUri = "spotify:playlist:" + id;
                spotifyWebUrl = "https://open.spotify.com/playlist/" + id;
            }
            else if (uriMatch.Success)
            {
                string id = uriMatch.Groups[1].Value;
                spotifyUri = "spotify:playlist:" + id;
                spotifyWebUrl = "https://open.spotify.com/playlist/" + id;
            }

            if (!string.IsNullOrEmpty(spotifyWebUrl))
            {
                try
                {
                    string json = HttpGet("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(spotifyWebUrl), 4500);
                    var dict = JsonUtil.DeserializeDict(json);
                    string title = dict.ContainsKey("title") ? Convert.ToString(dict["title"]) : "Spotify Playlist";
                    string thumb = dict.ContainsKey("thumbnail_url") ? Convert.ToString(dict["thumbnail_url"]) : "";
                    return new SearchPlaylistDto
                    {
                        id = spotifyUri,
                        title = title,
                        creator = "Spotify",
                        artworkUrl = thumb,
                        trackCount = 0,
                        source = "saved",
                        spotifyUri = spotifyUri
                    };
                }
                catch { }
            }

            // Personal Spotify playlist name (e.g. "Liked Songs", "Night Drive", "V-Pop Chill")
            return new SearchPlaylistDto
            {
                id = "saved_" + SpotifyBridge.ComputeHash(raw.ToLowerInvariant()),
                title = raw,
                creator = "My Spotify Library",
                artworkUrl = "",
                trackCount = 0,
                source = "saved",
                spotifyUri = spotifyUri
            };
        }
    }
}

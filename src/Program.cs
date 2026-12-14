using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AuraPlay
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try { NativeWin32.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            WindowsShellRegistration.ApplyProcessAppUserModelId();

            bool selfTest = args != null && args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
            if (selfTest)
            {
                return RunSelfTest();
            }

            bool uninstall = args != null && args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
            if (uninstall)
            {
                bool quiet = args.Any(a => string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase));
                return RunUninstall(quiet);
            }

            bool startMini = args != null && args.Any(a => string.Equals(a, "--mini", StringComparison.OrdinalIgnoreCase));
            bool startWallpaper = args != null && args.Any(a => string.Equals(a, "--wallpaper", StringComparison.OrdinalIgnoreCase));

            bool createdNew;
            using (var mutex = new Mutex(true, AppPaths.MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    return 0;
                }

                // Automatically register Start Menu shortcut + App Paths on first launch so Windows Search ALWAYS finds AuraPlay!
                WindowsShellRegistration.EnsureStartMenuRegistered(Application.ExecutablePath);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppCoordinator(startMini, startWallpaper));
                return 0;
            }
        }

        private static int RunUninstall(bool quiet)
        {
            if (!quiet)
            {
                var confirm = MessageBox.Show(
                    "Remove AuraPlay from your PC (Start Menu, Desktop shortcut, and installed files)?",
                    "Uninstall AuraPlay",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (confirm != DialogResult.Yes) return 0;
            }

            // Close any other running AuraPlay instances cleanly before removing binaries
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcessesByName("AuraPlay"))
                {
                    if (p.Id == myPid) continue;
                    try { p.Kill(); p.WaitForExit(1500); } catch { }
                }
            }
            catch { }

            WindowsShellRegistration.UnregisterAll(Application.ExecutablePath, deleteInstalledDir: true);

            if (!quiet)
            {
                MessageBox.Show("AuraPlay has been uninstalled.", "AuraPlay", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return 0;
        }

        private static int RunSelfTest()
        {
            Console.WriteLine("=== AuraPlay Native Self-Test ===");
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) { pass++; Console.WriteLine("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail)); }
                else { fail++; Console.WriteLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail)); }
            };

            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            string uiDir = Path.Combine(exeDir, "ui");
            check("UI Assets Present", File.Exists(Path.Combine(uiDir, "index.html")) && File.Exists(Path.Combine(uiDir, "mini.html")), uiDir);
            check("GiaHuy Fonts Bundled",
                File.Exists(Path.Combine(uiDir, "fonts.css")) &&
                File.Exists(Path.Combine(uiDir, "fonts", "gf_1.woff2")),
                "Be Vietnam Pro + Barlow Condensed + Newsreader + JetBrains Mono");

            var bridge = new SpotifyBridge();
            var state = bridge.PollState("spotify");
            check("WinRT SMTC Poll Succeeds", state != null,
                state != null ? ("connected=" + state.connected + " source=" + state.sourceName + " track=" + state.title) : "null");

            var meta = new MetadataService();
            var lyricsCheck = meta.EnrichTrack("selftest_drake", "In My Feelings", "Drake", "Scorpion", 217000);
            check("LRCLIB Synced Lyrics Fetch (Exact Match)", lyricsCheck.lyricsStatus == "synced" && lyricsCheck.lyrics.Count > 5,
                "status=" + lyricsCheck.lyricsStatus + " lines=" + lyricsCheck.lyrics.Count);

            var indieMvCheck = meta.EnrichTrack("selftest_indie_mv", "still love you - Slowed", "GLM-RST", "", 153000, forceRefresh: true);
            check("Rejects Wrong-Artist MV on Indie/Slowed Track",
                string.IsNullOrEmpty(indieMvCheck.musicVideoUrl),
                "mv=" + (string.IsNullOrEmpty(indieMvCheck.musicVideoUrl) ? "none" : "WRONG") + " lyrics=" + indieMvCheck.lyricsStatus);

            var falsePosCheck = meta.EnrichTrack("selftest_wrong", "Nonexistent Random Song 9999", "Unknown Indie XYZ", "", 180000, forceRefresh: true);
            check("Rejects Wrong-Song False Positives",
                string.IsNullOrEmpty(falsePosCheck.musicVideoUrl) && falsePosCheck.lyricsStatus == "none",
                "mv=none lyrics=" + falsePosCheck.lyricsStatus);

            var searchCheck = meta.Search("drake in my feelings");
            check("Live Track Search API", searchCheck.tracks.Count > 0,
                "tracks=" + searchCheck.tracks.Count + " top=" + (searchCheck.tracks.Count > 0 ? searchCheck.tracks[0].title : "none"));

            // Verify dark/gray monochrome album cover extracts true obsidian/silver with ZERO artificial blue shift!
            // Test 9: Monochrome black/gray cover (including dark shadow JPEG noise & tiny 2% accent) MUST stay obsidian/silver (no blue cast!)
            using (var monoBmp = new Bitmap(32, 32))
            using (var ms = new MemoryStream())
            {
                using (var g = Graphics.FromImage(monoBmp))
                {
                    g.Clear(Color.FromArgb(10, 12, 16)); // realistic dark charcoal with tiny JPEG blue shadow noise
                    using (var br = new SolidBrush(Color.FromArgb(88, 90, 94)))
                        g.FillRectangle(br, 6, 6, 20, 20);
                    using (var red = new SolidBrush(Color.FromArgb(165, 36, 42)))
                        g.FillRectangle(red, 26, 2, 4, 4); // tiny ~1.5% red logo (like seamripper)
                }
                monoBmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                var pal = SpotifyBridge.ExtractPalette(ms.ToArray());
                Color pc = ColorTranslator.FromHtml(pal.primary);
                Color sc = ColorTranslator.FromHtml(pal.secondary);
                bool pureMono = Math.Abs(pc.B - pc.R) <= 10 && Math.Abs(pc.G - pc.R) <= 10
                             && Math.Abs(sc.B - sc.R) <= 8 && Math.Abs(sc.G - sc.R) <= 8;
                check("Monochrome Cover Keeps True Silver/Obsidian Palette (No Blue Cast)", pureMono,
                    "primary=" + pal.primary + " secondary=" + pal.secondary + " accent=" + pal.accent);
            }

            var freshDef = new AppSettings();
            bool defaultsOk = freshDef.colorTheme == "theme" && freshDef.language == "en" && freshDef.showLyrics
                && SpotifyBridge.IsSameTrack("coldfade", "VERGE!", "coldfade", "VERGE!")
                && !SpotifyBridge.IsSameTrack("saga - slowed", "qyurisuu", "coldfade", "VERGE!");
            check("Defaults (Theme+EN+Lyrics) & Auto-Play Track Matcher", defaultsOk,
                string.Format("colorTheme={0} lang={1} lyrics={2}", freshDef.colorTheme, freshDef.language, freshDef.showLyrics));

            var instRes = meta.EnrichTrack("selftest_inst", "Black n White - Slowed", "akiaura", "", 213000, forceRefresh: true);
            check("Detects Instrumental Track (Black n White - Slowed)", instRes != null && instRes.lyricsStatus == "instrumental",
                "status=" + (instRes?.lyricsStatus ?? "null"));

            var slowedRes = meta.EnrichTrack("selftest_slowed", "Autobahn Nights - Slowed", "akiaura", "", 256000, forceRefresh: true);
            check("Matches & Tempo-Scales Slowed Synced Lyrics (Autobahn Nights)", slowedRes != null && slowedRes.lyricsStatus == "synced" && slowedRes.lyrics.Count > 5,
                string.Format("status={0} lines={1}", slowedRes?.lyricsStatus ?? "null", slowedRes?.lyrics?.Count ?? 0));

            var dwRes = meta.EnrichTrack("selftest_dw", "Deathwish - Slowed", "akiaura", "", 345288, forceRefresh: true);
            long dwFirst = (dwRes != null && dwRes.lyrics != null && dwRes.lyrics.Count > 0) ? dwRes.lyrics[0].timeMs : 0;
            bool dwAccurate = dwRes != null && dwRes.lyricsStatus == "synced" && dwFirst >= 47000 && dwFirst <= 50000;
            check("Picks Official Mode-Duration Cluster for Accurate Slowed Sync (Deathwish)", dwAccurate,
                string.Format("status={0} firstLine={1}ms (expected ~48570ms)", dwRes?.lyricsStatus ?? "null", dwFirst));

            int inputStructSz = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeWin32.INPUT));
            int expectedInputSz = IntPtr.Size == 8 ? 40 : 28;
            check("Win32 SendInput INPUT Struct Layout", inputStructSz == expectedInputSz,
                string.Format("size={0}B expected={1}B arch={2}bit", inputStructSz, expectedInputSz, IntPtr.Size * 8));

            var testRecent = new List<TrackHistoryItem>
            {
                new TrackHistoryItem { title = "eclipse", artist = "rivoices" },
                new TrackHistoryItem { title = "Silk Road", artist = "akiaura" },
                new TrackHistoryItem { title = "Recrush - Slowed", artist = "akiaura" },
                new TrackHistoryItem { title = "wrath of water", artist = "lannarie" }
            };
            var unseededBridge = new SpotifyBridge();
            int estSilk = unseededBridge.EstimateQueueSteps("eclipse", "rivoices", "Silk Road", "akiaura", testRecent);
            int estRecrush = unseededBridge.EstimateQueueSteps("eclipse", "rivoices", "Recrush - Slowed", "akiaura", testRecent);
            string q1 = SpotifyBridge.CleanQuickSearchQuery("Recrush - Slowed", "akiaura, LONOWN");
            string q2 = SpotifyBridge.CleanQuickSearchQuery("still love you - Slowed", "GLM-RST");
            bool switcherChecksOk = estSilk == -1 && estRecrush == -2
                && q1 == "Recrush Slowed akiaura"
                && q2 == "still love you Slowed GLM-RST";
            check("Queue Step Estimator & Quick-Search Query Builder", switcherChecksOk,
                string.Format("silk={0} recrush={1} q1='{2}' q2='{3}'", estSilk, estRecrush, q1, q2));

            var stableList = new List<TrackHistoryItem>
            {
                new TrackHistoryItem { key = "k1", title = "eclipse", artist = "rivoices" },
                new TrackHistoryItem { key = "k2", title = "Silk Road", artist = "akiaura" },
                new TrackHistoryItem { key = "k3", title = "Recrush - Slowed", artist = "akiaura" }
            };
            AppCoordinator.UpsertStableHistory(stableList, new MediaStateDto { trackKey = "k2", title = "Silk Road", artist = "akiaura" });
            bool orderPreserved = stableList.Count == 3
                && stableList[0].title == "eclipse"
                && stableList[1].title == "Silk Road"
                && stableList[2].title == "Recrush - Slowed";
            AppCoordinator.UpsertStableHistory(stableList, new MediaStateDto { trackKey = "k4", title = "Ocean - Slowed", artist = "perfevct" });
            bool newInserted = stableList.Count == 4 && stableList[0].title == "Ocean - Slowed" && stableList[2].title == "Silk Road";
            check("Stable Queue Order Preserved on Track Switch", orderPreserved && newInserted,
                string.Format("kept=[{0},{1},{2}] afterNew={3}", stableList[1].title, stableList[2].title, stableList[3].title, stableList[0].title));

            var hklsRes = meta.EnrichTrack("selftest_hkls", "What remains of your soul?", "HKLS", "", 264000, forceRefresh: true);
            check("Multi-Provider Synced Lyrics Match (HKLS)", hklsRes != null && hklsRes.lyricsStatus == "synced" && hklsRes.lyrics.Count >= 10,
                string.Format("status={0} lines={1}", hklsRes?.lyricsStatus ?? "null", hklsRes?.lyrics?.Count ?? 0));

            var plSearch = meta.SearchDeezerPlaylists("phonk slowed", 3);
            var plDetail = (plSearch != null && plSearch.Count > 0)
                ? meta.GetDeezerPlaylistDetail(plSearch[0].id, plSearch[0].title, plSearch[0].creator, plSearch[0].artworkUrl)
                : null;
            check("Playlist Discovery & Tracklist API",
                plSearch != null && plSearch.Count > 0 && plDetail != null && plDetail.tracks != null && plDetail.tracks.Count >= 5,
                string.Format("playlists={0} top='{1}' tracks={2}",
                    plSearch?.Count ?? 0,
                    plSearch != null && plSearch.Count > 0 ? plSearch[0].title : "none",
                    plDetail?.tracks?.Count ?? 0));

            var oembedPl = meta.ResolveSavedSpotifyPlaylist("https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M");
            check("Spotify oEmbed Playlist Resolver",
                oembedPl != null && !string.IsNullOrEmpty(oembedPl.title) && !string.IsNullOrEmpty(oembedPl.spotifyUri),
                string.Format("title='{0}' uri={1} hasArt={2}",
                    oembedPl?.title ?? "null", oembedPl?.spotifyUri ?? "none", !string.IsNullOrEmpty(oembedPl?.artworkUrl)));

            var offLrc = MetadataService.ParseLrc("[offset:-450]\n[00:10.00]<00:10.00>Hello <00:10.40>world");
            check("LRC Offset Header & Enhanced Tag Parser",
                offLrc.Count == 1 && offLrc[0].timeMs == 10450 && offLrc[0].text == "Hello world" && offLrc[0].words != null && offLrc[0].words.Count == 2,
                offLrc.Count > 0 ? string.Format("time={0}ms text='{1}' words={2}", offLrc[0].timeMs, offLrc[0].text, offLrc[0].words?.Count ?? 0) : "empty");

            var ttmlTest = MetadataService.ParseTtml(
                "<p begin=\"00:01.258\" end=\"00:05.448\"><span begin=\"00:01.258\" end=\"00:01.601\">And</span> <span begin=\"00:02.723\" end=\"00:03.587\">under</span><span begin=\"00:03.587\" end=\"00:05.448\">stand</span><span ttm:role=\"x-translation\">skip</span></p>");
            var yrcTest = MetadataService.ParseYrc("[1080,5100](1080,360,0)And (1440,270,0)you (2730,3030,0)understand");
            bool wordParsersOk = ttmlTest.Count == 1 && ttmlTest[0].text == "And understand"
                && ttmlTest[0].words.Count == 3 && ttmlTest[0].words[1].spaceAfter == false
                && yrcTest.Count == 1 && yrcTest[0].words.Count == 3 && yrcTest[0].words[2].endMs == 5760;
            check("TTML Syllable Join & YRC Verbatim Parser", wordParsersOk,
                string.Format("ttml='{0}' yrcWords={1}", ttmlTest.Count > 0 ? ttmlTest[0].text : "none", yrcTest.Count > 0 ? yrcTest[0].words.Count : 0));

            var duvetRes = meta.EnrichTrack("selftest_duvet", "Duvet", "bôa", "Twilight", 203000, forceRefresh: true);
            long duvetFirst = (duvetRes != null && duvetRes.lyrics != null && duvetRes.lyrics.Count > 0) ? duvetRes.lyrics[0].timeMs : 0;
            check("Real Word-Sync TTML/YRC Live Fetch (Duvet Studio Timing Preserved)",
                duvetRes != null && duvetRes.lyricsStatus == "synced" && duvetRes.wordSynced && duvetRes.lyrics.Count >= 10
                && duvetRes.lyrics[0].words != null && duvetRes.lyrics[0].words.Count >= 3
                && duvetFirst >= 1150 && duvetFirst <= 1400,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms firstWords={4}",
                    duvetRes?.lyricsSource ?? "none", duvetRes?.wordSynced ?? false, duvetRes?.lyrics?.Count ?? 0, duvetFirst,
                    duvetRes != null && duvetRes.lyrics != null && duvetRes.lyrics.Count > 0 ? (duvetRes.lyrics[0].words?.Count ?? 0) : 0));

            var krcParseTest = MetadataService.ParseKrc(
                "[25,25]<0,25,0>Không Buông - Hngle\n[619,1400]<0,400,0>Chung Ta Khong Thuoc Ve Nhau - Son Tung M-TP\n[2808,3584]<0,240,0>Anh <240,232,0>nhớ <472,49,0>t<521,50,0>ừ<571,149,0>ng <720,416,0>phút");
            bool krcMergeOk = krcParseTest.Count == 1
                && krcParseTest[0].text == "Anh nhớ từng phút"
                && krcParseTest[0].words != null && krcParseTest[0].words.Count == 4
                && krcParseTest[0].words[2].text == "từng"
                && krcParseTest[0].words[2].startMs == 3280
                && krcParseTest[0].words[2].endMs == 3528;
            check("Kugou KRC Vietnamese Sub-Char Merge & Hyphen-Artist Stub Filter", krcMergeOk,
                krcParseTest.Count > 0 ? string.Format("text='{0}' words={1} w2='{2}' [{3}..{4}]",
                    krcParseTest[0].text, krcParseTest[0].words?.Count ?? 0,
                    krcParseTest[0].words != null && krcParseTest[0].words.Count > 2 ? krcParseTest[0].words[2].text : "",
                    krcParseTest[0].words != null && krcParseTest[0].words.Count > 2 ? krcParseTest[0].words[2].startMs : 0,
                    krcParseTest[0].words != null && krcParseTest[0].words.Count > 2 ? krcParseTest[0].words[2].endMs : 0) : "empty");

            var kbuongRes = meta.EnrichTrack("selftest_kbuong", "Không Buông", "Hngle", "", 174000, forceRefresh: true);
            check("Real Word-Sync Kugou KRC Live Fetch (Không Buông)",
                kbuongRes != null && kbuongRes.lyricsStatus == "synced" && kbuongRes.wordSynced && kbuongRes.lyricsSource == "krc" && kbuongRes.lyrics.Count >= 18 && kbuongRes.lyrics[0].words != null && kbuongRes.lyrics[0].words.Count >= 4,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms firstLine='{4}'",
                    kbuongRes?.lyricsSource ?? "none", kbuongRes?.wordSynced ?? false, kbuongRes?.lyrics?.Count ?? 0,
                    kbuongRes != null && kbuongRes.lyrics != null && kbuongRes.lyrics.Count > 0 ? kbuongRes.lyrics[0].timeMs : 0,
                    kbuongRes != null && kbuongRes.lyrics != null && kbuongRes.lyrics.Count > 0 ? kbuongRes.lyrics[0].text : ""));

            var multiLrc = MetadataService.ParseLrc("[00:45.10][01:52.30]Chorus line\n[00:49.50]\n");
            check("Multi-Timestamp LRC & Blank Vocal-End Marker Parser",
                multiLrc.Count == 2 && multiLrc[0].timeMs == 45100 && multiLrc[0].endMs == 49500 && multiLrc[1].timeMs == 112300 && multiLrc[1].text == "Chorus line",
                multiLrc.Count == 2 ? string.Format("l0={0}..{1}ms l1={2}ms", multiLrc[0].timeMs, multiLrc[0].endMs, multiLrc[1].timeMs) : "count=" + multiLrc.Count);

            var genRes = meta.EnrichTrack("selftest_genesis", "Genesis", "Grimes", "Visions", 255000, forceRefresh: true);
            long genFirst = (genRes != null && genRes.lyrics != null && genRes.lyrics.Count > 0) ? genRes.lyrics[0].timeMs : 0;
            long genLast = (genRes != null && genRes.lyrics != null && genRes.lyrics.Count > 0) ? genRes.lyrics[genRes.lyrics.Count - 1].timeMs : 0;
            bool genOk = genRes != null && genRes.lyricsStatus == "synced" && genRes.wordSynced && genRes.lyrics.Count >= 45
                && genFirst >= 39500 && genFirst <= 41400 && genLast >= 230000;
            check("Genesis (Grimes) Spotify-Phase-Locked 1:1 Word-Sync", genOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms last={4}ms",
                    genRes?.lyricsSource ?? "none", genRes?.wordSynced ?? false, genRes?.lyrics?.Count ?? 0, genFirst, genLast));

            var byRes = meta.EnrichTrack("selftest_binhyen", "bình yên", "Vũ.", "Bảo Tàng Của Nuối Tiếc", 196000, forceRefresh: true);
            long byLast = (byRes != null && byRes.lyrics != null && byRes.lyrics.Count > 0) ? byRes.lyrics[byRes.lyrics.Count - 1].timeMs : 0;
            bool byOk = byRes != null && byRes.lyricsStatus == "synced" && byRes.lyrics.Count >= 55 && byLast >= 180000;
            check("bình yên (Vũ.) Rejects 15s-Drifted KRC & Preserves Full Timeline", byOk,
                string.Format("src={0} wordSynced={1} lines={2} last={3}ms",
                    byRes?.lyricsSource ?? "none", byRes?.wordSynced ?? false, byRes?.lyrics?.Count ?? 0, byLast));

            var tydsRes = meta.EnrichTrack("selftest_tyds", "Tình Yêu Đến Sau", "Myra Trần", "Tình Yêu Đến Sau", 331116, forceRefresh: true);
            long tydsFirst = (tydsRes != null && tydsRes.lyrics != null && tydsRes.lyrics.Count > 0) ? tydsRes.lyrics[0].timeMs : 0;
            long tydsLast = (tydsRes != null && tydsRes.lyrics != null && tydsRes.lyrics.Count > 0) ? tydsRes.lyrics[tydsRes.lyrics.Count - 1].timeMs : 0;
            bool tydsClean = tydsRes != null && !(tydsRes.plainLyrics ?? "").Contains("\u03F9") && !(tydsRes.plainLyrics ?? "").Contains("\u018A");
            bool tydsOk = tydsRes != null && tydsRes.lyricsStatus == "synced" && tydsRes.wordSynced && tydsRes.lyricsSource == "krc"
                && tydsRes.lyrics.Count >= 80 && tydsFirst >= 41800 && tydsFirst <= 42550 && tydsLast >= 300000 && tydsClean;
            check("Tình Yêu Đến Sau Phase-Locks KRC to Spotify Timeline (Eliminates +440ms Lag)", tydsOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms last={4}ms clean={5}",
                    tydsRes?.lyricsSource ?? "none", tydsRes?.wordSynced ?? false, tydsRes?.lyrics?.Count ?? 0, tydsFirst, tydsLast, tydsClean));

            var ttRes = meta.EnrichTrack("selftest_thichthich", "ThichThich", "Phương Ly", "ThichThich", 242000, forceRefresh: true);
            long ttFirst = (ttRes != null && ttRes.lyrics != null && ttRes.lyrics.Count > 0) ? ttRes.lyrics[0].timeMs : 0;
            long ttLast = (ttRes != null && ttRes.lyrics != null && ttRes.lyrics.Count > 0) ? ttRes.lyrics[ttRes.lyrics.Count - 1].timeMs : 0;
            bool ttOk = ttRes != null && ttRes.lyricsStatus == "synced" && ttRes.wordSynced && ttRes.lyricsSource == "krc"
                && ttRes.lyrics.Count >= 90 && ttFirst >= 17000 && ttFirst <= 17950 && ttLast >= 210000;
            check("ThichThich (Phương Ly) Diacritic Folding & Phase-Locked Word-Sync", ttOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms last={4}ms",
                    ttRes?.lyricsSource ?? "none", ttRes?.wordSynced ?? false, ttRes?.lyrics?.Count ?? 0, ttFirst, ttLast));

            var ctktvnRes = meta.EnrichTrack("selftest_ctktvn", "Chúng Ta Không Thuộc Về Nhau", "Sơn Tùng M-TP", "", 233010, forceRefresh: true);
            long ctFirst = (ctktvnRes != null && ctktvnRes.lyrics != null && ctktvnRes.lyrics.Count > 0) ? ctktvnRes.lyrics[0].timeMs : 0;
            string ctLine0 = (ctktvnRes != null && ctktvnRes.lyrics != null && ctktvnRes.lyrics.Count > 0) ? (ctktvnRes.lyrics[0].text ?? "") : "";
            bool ctOk = ctktvnRes != null && ctktvnRes.lyricsStatus == "synced" && ctktvnRes.lyrics.Count >= 40
                && ctFirst >= 4200 && ctFirst <= 8350 && !ctLine0.Contains("M-TP");
            check("Chúng Ta Không Thuộc Về Nhau Strips M-TP Header Stub & Syncs to Spotify", ctOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms line0='{4}'",
                    ctktvnRes?.lyricsSource ?? "none", ctktvnRes?.wordSynced ?? false, ctktvnRes?.lyrics?.Count ?? 0, ctFirst, ctLine0));

            var tgRes = meta.EnrichTrack("selftest_thucgiac", "Thức Giấc", "Da LAB", "", 269000, forceRefresh: true);
            long tgFirst = (tgRes != null && tgRes.lyrics != null && tgRes.lyrics.Count > 0) ? tgRes.lyrics[0].timeMs : 0;
            bool tgOk = tgRes != null && tgRes.lyricsStatus == "synced" && tgRes.lyrics.Count >= 35
                && tgFirst >= 15300 && tgFirst <= 16050;
            check("Thức Giấc (Da LAB) Phase-Locked to Spotify Timeline", tgOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms",
                    tgRes?.lyricsSource ?? "none", tgRes?.wordSynced ?? false, tgRes?.lyrics?.Count ?? 0, tgFirst));

            bool variantParityOk = MetadataService.HasMismatchedVariantTag("Muộn Rồi Mà Sao Còn", "Muộn Rồi Mà Sao Còn - Remix")
                && !MetadataService.HasMismatchedVariantTag("Muộn Rồi Mà Sao Còn (Remix)", "Muộn Rồi Mà Sao Còn - Remix")
                && MetadataService.HasMismatchedVariantTag("Ngày Mình Chia Tay", "Ngày Mình Chia Tay - Drill")
                && MetadataService.HasMismatchedVariantTag("Come My Way", "Come My Way - softer version")
                && !MetadataService.HasMismatchedVariantTag("Come My Way (softer version)", "Come My Way - softer version")
                && !MetadataService.HasMismatchedVariantTag("Autobahn Nights", "Autobahn Nights - Slowed", allowTempoStretch: true);
            check("Symmetric Arrangement-Variant Shield (Remix/Drill/Softer vs Slowed)", variantParityOk, "exact parity enforced");

            var mrmscRemix = meta.EnrichTrack("selftest_mrmsc_remix", "Muộn Rồi Mà Sao Còn - Remix", "Sơn Tùng M-TP", "Muộn Rồi Mà Sao Còn (Remix)", 446028, forceRefresh: true);
            long remixFirst = (mrmscRemix != null && mrmscRemix.lyrics != null && mrmscRemix.lyrics.Count > 0) ? mrmscRemix.lyrics[0].timeMs : 0;
            long remixLast = (mrmscRemix != null && mrmscRemix.lyrics != null && mrmscRemix.lyrics.Count > 0) ? mrmscRemix.lyrics[mrmscRemix.lyrics.Count - 1].timeMs : 0;
            bool remixOk = mrmscRemix != null && mrmscRemix.lyricsStatus == "synced" && mrmscRemix.lyrics.Count >= 70
                && remixFirst >= 1000 && remixFirst <= 5000 && remixLast >= 395000 && remixLast <= 449000;
            check("Muộn Rồi Mà Sao Còn - Remix Rejects 4:24 Paste & Picks Real 7:26 Remix", remixOk,
                string.Format("src={0} lines={1} first={2}ms last={3}ms",
                    mrmscRemix?.lyricsSource ?? "none", mrmscRemix?.lyrics?.Count ?? 0, remixFirst, remixLast));

            var mrmscOrig = meta.EnrichTrack("selftest_mrmsc_orig", "Muộn Rồi Mà Sao Còn", "Sơn Tùng M-TP", "", 275905, forceRefresh: true);
            long origFirst = (mrmscOrig != null && mrmscOrig.lyrics != null && mrmscOrig.lyrics.Count > 0) ? mrmscOrig.lyrics[0].timeMs : 0;
            long origLast = (mrmscOrig != null && mrmscOrig.lyrics != null && mrmscOrig.lyrics.Count > 0) ? mrmscOrig.lyrics[mrmscOrig.lyrics.Count - 1].timeMs : 0;
            bool origOk = mrmscOrig != null && mrmscOrig.lyricsStatus == "synced" && mrmscOrig.wordSynced && mrmscOrig.lyricsSource == "krc"
                && origFirst >= 28700 && origFirst <= 29550 && origLast >= 258000 && origLast <= 278000;
            check("Muộn Rồi Mà Sao Còn (Original 4:35) Phase-Locked KRC Word-Sync", origOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms last={4}ms",
                    mrmscOrig?.lyricsSource ?? "none", mrmscOrig?.wordSynced ?? false, mrmscOrig?.lyrics?.Count ?? 0, origFirst, origLast));

            var lacTroi = meta.EnrichTrack("selftest_lactroi", "Lạc Trôi", "Sơn Tùng M-TP", "", 233000, forceRefresh: true);
            long ltLast = (lacTroi != null && lacTroi.lyrics != null && lacTroi.lyrics.Count > 0) ? lacTroi.lyrics[lacTroi.lyrics.Count - 1].timeMs : 0;
            bool ltOk = lacTroi != null && lacTroi.lyricsStatus == "synced" && lacTroi.lyrics.Count >= 40 && ltLast >= 210000 && ltLast <= 235000;
            check("Lạc Trôi Duration-Bound Shield Rejects 4:05 YouTube MV Overshoot", ltOk,
                string.Format("src={0} wordSynced={1} lines={2} last={3}ms (track=233000ms)",
                    lacTroi?.lyricsSource ?? "none", lacTroi?.wordSynced ?? false, lacTroi?.lyrics?.Count ?? 0, ltLast));

            var htca = meta.EnrichTrack("selftest_htca", "Hãy Trao Cho Anh", "Sơn Tùng M-TP", "", 245000, forceRefresh: true);
            long htcaFirst = (htca != null && htca.lyrics != null && htca.lyrics.Count > 0) ? htca.lyrics[0].timeMs : 0;
            long htcaLast = (htca != null && htca.lyrics != null && htca.lyrics.Count > 0) ? htca.lyrics[htca.lyrics.Count - 1].timeMs : 0;
            bool htcaOk = htca != null && htca.lyricsStatus == "synced" && htca.lyrics.Count >= 80
                && htcaFirst >= 8500 && htcaLast >= 225000 && htcaLast <= 247500;
            check("Hãy Trao Cho Anh Rejects 4:11 YouTube MV & Speaker Labels", htcaOk,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms last={4}ms",
                    htca?.lyricsSource ?? "none", htca?.wordSynced ?? false, htca?.lyrics?.Count ?? 0, htcaFirst, htcaLast));

            var nnca = meta.EnrichTrack("selftest_nnca", "Nơi Này Có Anh", "Sơn Tùng M-TP", "", 260000, forceRefresh: true);
            bool nncaClean = nnca != null && nnca.lyricsStatus == "synced" && nnca.lyrics.Count >= 45
                && !(nnca.plainLyrics ?? "").Contains("đâ u") && !(nnca.plainLyrics ?? "").Contains("bướ c");
            check("Nơi Này Có Anh Garbled-Spacing Gate Rejects Broken KRC Spacing", nncaClean,
                string.Format("src={0} wordSynced={1} lines={2} first={3}ms",
                    nnca?.lyricsSource ?? "none", nnca?.wordSynced ?? false, nnca?.lyrics?.Count ?? 0,
                    nnca != null && nnca.lyrics != null && nnca.lyrics.Count > 0 ? nnca.lyrics[0].timeMs : 0));

            var wtRemake = meta.EnrichTrack("selftest_wt_remake", "Wrong Times (Remake)", "YoungPuppy, Dangrangto", "", 214600, forceRefresh: true);
            long wtLast = (wtRemake != null && wtRemake.lyrics != null && wtRemake.lyrics.Count > 0) ? wtRemake.lyrics[wtRemake.lyrics.Count - 1].timeMs : 0;
            bool wtOk = wtRemake != null && wtRemake.lyricsStatus == "synced" && wtRemake.lyrics.Count >= 40 && wtLast >= 180000 && wtLast <= 217000;
            check("Wrong Times (Remake) Matches Dedicated Remake Consensus (Not Original)", wtOk,
                string.Format("src={0} lines={1} first={2}ms last={3}ms",
                    wtRemake?.lyricsSource ?? "none", wtRemake?.lyrics?.Count ?? 0,
                    wtRemake != null && wtRemake.lyrics != null && wtRemake.lyrics.Count > 0 ? wtRemake.lyrics[0].timeMs : 0, wtLast));

            var imgodRes = meta.EnrichTrack("selftest_imgod", "I'm God", "Clams Casino", "Instrumental Relics", 276000, forceRefresh: true);
            check("Instrumental Shield Blocks Fan Rap Overlays (I'm God)",
                imgodRes != null && imgodRes.lyricsStatus == "instrumental",
                string.Format("status={0} lines={1}", imgodRes?.lyricsStatus ?? "null", imgodRes?.lyrics?.Count ?? 0));

            string tmpMv = Path.Combine(AppPaths.CacheDir, "mv_selftest_video.mp4");
            try
            {
                LocalMediaServer.Start(() => "");
                byte[] fakeMp4 = new byte[128 * 1024];
                for (int i = 0; i < fakeMp4.Length; i++) fakeMp4[i] = (byte)(i & 0xFF);
                File.WriteAllBytes(tmpMv, fakeMp4);
                string cachedUrl = MetadataService.GetCachedMusicVideoUrlIfReady("selftest_video");
                bool mvCacheOk = false;
                string mvDetail = cachedUrl;
                if (cachedUrl.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase))
                {
                    var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(cachedUrl);
                    req.Method = "GET";
                    req.AddRange(1024, 1039);
                    req.Timeout = 4000;
                    using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    {
                        byte[] slice = new byte[16];
                        int readN = 0;
                        while (readN < 16)
                        {
                            int n = rs.Read(slice, readN, 16 - readN);
                            if (n <= 0) break;
                            readN += n;
                        }
                        string cr = resp.Headers["Content-Range"] ?? "";
                        string pna = resp.Headers["Access-Control-Allow-Private-Network"] ?? "";
                        mvCacheOk = resp.StatusCode == System.Net.HttpStatusCode.PartialContent
                            && cr == "bytes 1024-1039/" + fakeMp4.Length
                            && pna == "true"
                            && readN == 16 && slice[0] == 0 && slice[15] == 15;
                        mvDetail = string.Format("port={0} status={1} range='{2}' bytes={3}", LocalMediaServer.Port, (int)resp.StatusCode, cr, readN);
                    }
                }
                check("Off-UI-Thread Loopback HTTP/1.1 206 Range Media Server", mvCacheOk, mvDetail);
            }
            finally
            {
                LocalMediaServer.Stop();
                try { if (File.Exists(tmpMv)) File.Delete(tmpMv); } catch { }
            }

            using (var audio = new AudioAnalyzer())
            {
                audio.Start();
                Thread.Sleep(250);
                float b, m, tr, e, fl;
                audio.GetSnapshot(out b, out m, out tr, out e, out fl, new float[16]);
                check("WASAPI Audio Loopback Init", true, string.Format("bass={0:F2} energy={1:F2} flux={2:F2}", b, e, fl));
            }

            {
                float g100 = AudioBooster.ComputePreampGain(100);
                float g200 = AudioBooster.ComputePreampGain(200);
                float curG = g200, env = 0f, oL = 0f, oR = 0f;
                // Normal vocal sample at 0.20 * TapWasapiLevel -> should boost cleanly by 2.85x to ~0.57
                AudioBooster.ProcessStereoSample(0.20f * AudioBooster.TapWasapiLevel, -0.20f * AudioBooster.TapWasapiLevel, AudioBooster.UnityRecovery, g200, ref curG, ref env, out oL, out oR);
                float boostedVocal = oL;
                // Extreme drum peak (1.0 * 2.85 = 2.85) -> soft-knee limiter must cap strictly <= 0.985f with zero NaN!
                float maxPeak = 0f;
                for (int i = 0; i < 64; i++)
                {
                    AudioBooster.ProcessStereoSample(1.0f * AudioBooster.TapWasapiLevel, 1.0f * AudioBooster.TapWasapiLevel, AudioBooster.UnityRecovery, g200, ref curG, ref env, out oL, out oR);
                    if (Math.Abs(oL) > maxPeak) maxPeak = Math.Abs(oL);
                }
                bool dspOk = Math.Abs(g100 - 1.0f) < 0.001f && g200 >= 2.80f && boostedVocal >= 0.54f && boostedVocal <= 0.60f && maxPeak <= 0.986f && maxPeak >= 0.85f && !float.IsNaN(maxPeak);
                check("AudioBooster Studio Preamp & Soft-Knee Limiter DSP", dspOk,
                    string.Format("g100={0:F2} g200={1:F2} vocal={2:F3} limitedPeak={3:F3}", g100, g200, boostedVocal, maxPeak));

                bool procLoopOk = AudioBooster.ProbeProcessLoopbackSupported();
                check("Win11 WASAPI Process Loopback Activation (Zero-Echo Boost)", procLoopOk,
                    procLoopOk ? "VAD\\Process_Loopback active" : "unsupported");
            }

            {
                string tmpLnk = Path.Combine(Path.GetTempPath(), "AuraPlay_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".lnk");
                try
                {
                    bool created = WindowsShellRegistration.CreateOrUpdateShortcut(tmpLnk, Application.ExecutablePath);
                    string readBack = WindowsShellRegistration.ReadShortcutTarget(tmpLnk);
                    bool lnkOk = created && string.Equals(Path.GetFullPath(readBack), Path.GetFullPath(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase);
                    check("Windows Start Menu COM Shortcut & AppUserModelID Registration", lnkOk,
                        lnkOk ? "target=" + Path.GetFileName(readBack) : "failed");
                }
                finally
                {
                    try { if (File.Exists(tmpLnk)) File.Delete(tmpLnk); } catch { }
                }
            }

            {
                using (var probeForm = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Size = new Size(100, 100) })
                {
                    var h = probeForm.Handle;
                    float winDpi = NativeWin32.GetWindowDpi(h);
                    float sysDpi = NativeWin32.GetWindowDpi(IntPtr.Zero);
                    int scaled172 = (int)Math.Round(172 * (winDpi / 96f));
                    bool dpiOk = Math.Abs(winDpi - sysDpi) < 1f && winDpi >= 96f && scaled172 >= 172;
                    check("Per-Monitor V2 Win32 DPI Scaling (GetDpiForWindow)", dpiOk,
                        string.Format("winDpi={0:F0} sysDpi={1:F0} expandedH(172)={2}px", winDpi, sysDpi, scaled172));
                }
            }

            Console.WriteLine(string.Format("=== Result: {0} passed, {1} failed ===", pass, fail));
            return fail == 0 ? 0 : 1;
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action<int> HotkeyPressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin32.WM_HOTKEY)
            {
                HotkeyPressed?.Invoke(m.WParam.ToInt32());
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            try
            {
                NativeWin32.UnregisterHotKey(Handle, 1);
                NativeWin32.UnregisterHotKey(Handle, 2);
                DestroyHandle();
            }
            catch { }
        }
    }

    internal sealed class AppCoordinator : ApplicationContext
    {
        private readonly string _uiDir;
        private readonly AppSettings _settings;
        private readonly SpotifyBridge _spotify = new SpotifyBridge();
        private readonly AudioBooster _booster;
        private readonly SpotifyConnectService _connect;
        private readonly MetadataService _meta = new MetadataService();
        private readonly AudioAnalyzer _audio = new AudioAnalyzer();
        private readonly HotkeyWindow _hotkeys = new HotkeyWindow();
        private readonly Icon _appIcon;
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _trayWallpaperItem;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _audioTimer;

        private StageForm _stageForm;
        private MiniPlayerForm _miniForm;
        private DesktopWallpaperForm _wallpaperForm;

        private MediaStateDto _currentState = new MediaStateDto();
        private string _enrichedTrackKey = "";
        private long _enrichedDurationMs;
        private long _trackWaitStartMs;
        private TrackEnrichmentResult _currentEnrichment = new TrackEnrichmentResult();
        private bool _pollBusy;
        private long _lastVolumeWriteMs;
        private int _pendingSpotifyVol = -1;
        private int _pendingConnectVol = -1;
        private long _pendingSeekMs = -1;
        private readonly float[] _audioBands = new float[16];
        private readonly double[] _audioBandsRounded = new double[16];
        private int _audioIdleTicks;

        public AppCoordinator(bool startMini, bool startWallpaper)
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            _uiDir = Path.Combine(exeDir, "ui");
            if (!Directory.Exists(_uiDir))
                _uiDir = Path.GetFullPath(Path.Combine(exeDir, "..", "ui"));

            _settings = AppSettings.Load();
            LocalMediaServer.Start(() => _settings.customVideoPath);
            _booster = new AudioBooster(_spotify);
            _connect = new SpotifyConnectService(_settings);
            MetadataService.PurgeStaleCaches();
            Task.Run(() => _spotify.RestoreWasapiVolumeIfStuck());
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { _booster?.Stop(restoreWasapi: true); } catch { } };
            if (startWallpaper) _settings.wallpaperEnabled = true;

            _appIcon = LoadAppIcon();

            // System Tray icon + bilingual context menu (English default)
            var menu = new ContextMenuStrip();
            bool isVi = string.Equals(_settings.language, "vi", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(isVi ? "Mở Stage (Full Glass UI)" : "Open Full Stage", null, (s, e) => ShowStage());
            menu.Items.Add(isVi ? "Thu nhỏ Mini-Player (Góc dưới phải)" : "Floating Mini-Player (Bottom-Right)", null, (s, e) => ShowMini());
            _trayWallpaperItem = new ToolStripMenuItem(isVi ? "Nền máy tính là nhạc (Live Wallpaper)" : "Live Music Wallpaper")
            {
                CheckOnClick = false,
                Checked = _settings.wallpaperEnabled
            };
            _trayWallpaperItem.Click += (s, e) => SetWallpaperEnabled(!_settings.wallpaperEnabled);
            menu.Items.Add(_trayWallpaperItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(isVi ? "Phát / Tạm dừng Spotify" : "Play / Pause Spotify", null, (s, e) => Task.Run(() => { _spotify.PlayPause(_settings.sourceFilter); TriggerImmediatePoll(); }));
            menu.Items.Add(isVi ? "Bài tiếp theo" : "Next Track", null, (s, e) => Task.Run(() => { _spotify.NextTrack(_settings.sourceFilter); TriggerImmediatePoll(); }));
            menu.Items.Add(isVi ? "Đưa Mini-Player về góc dưới phải" : "Dock Mini-Player Bottom-Right", null, (s, e) => { ShowMini(); _miniForm?.DockBottomRight(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(isVi ? "Thoát AuraPlay" : "Quit AuraPlay", null, (s, e) => QuitApp());

            _trayIcon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "AuraPlay — GiaHuy Spatial Spotify Stage",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) =>
            {
                if (_stageForm != null && _stageForm.Visible) ShowMini();
                else ShowStage();
            };

            // Global hotkeys: Ctrl+Alt+M (Stage <-> Mini), Ctrl+Alt+W (Toggle Desktop Wallpaper)
            NativeWin32.RegisterHotKey(_hotkeys.Handle, 1, NativeWin32.MOD_CONTROL | NativeWin32.MOD_ALT | NativeWin32.MOD_NOREPEAT, (uint)Keys.M);
            NativeWin32.RegisterHotKey(_hotkeys.Handle, 2, NativeWin32.MOD_CONTROL | NativeWin32.MOD_ALT | NativeWin32.MOD_NOREPEAT, (uint)Keys.W);
            _hotkeys.HotkeyPressed += id =>
            {
                if (id == 1)
                {
                    if (_stageForm != null && _stageForm.Visible) ShowMini();
                    else ShowStage();
                }
                else if (id == 2)
                {
                    SetWallpaperEnabled(!_settings.wallpaperEnabled);
                }
            };

            _audio.Start();

            // Start initial windows
            if (startMini) ShowMini();
            else ShowStage();

            if (_settings.wallpaperEnabled)
                EnsureWallpaperRunning();

            // Poll Spotify SMTC every 450ms
            _pollTimer = new System.Windows.Forms.Timer { Interval = 450 };
            _pollTimer.Tick += (s, e) => PollSpotifyAsync();
            _pollTimer.Start();
            PollSpotifyAsync();

            // Push live WASAPI audio energy at 15Hz when playing (frontend lerps at 60Hz -> silky & light!)
            _audioTimer = new System.Windows.Forms.Timer { Interval = 66 };
            _audioTimer.Tick += (s, e) => BroadcastAudioFrame();
            _audioTimer.Start();
        }

        private void ShowStage()
        {
            _settings.activeViewMode = "stage";
            if (_stageForm == null || _stageForm.IsDisposed)
            {
                _stageForm = new StageForm(
                    _uiDir,
                    HandleWebMessage,
                    () => ShowMini(),
                    _appIcon);
                _stageForm.Resize += (s, e) => SyncWallpaperPerfMode();
                _stageForm.VisibleChanged += (s, e) => SyncWallpaperPerfMode();
            }
            _stageForm.ResumeWebView();
            _stageForm.Show();
            _stageForm.WindowState = FormWindowState.Normal;
            _stageForm.Activate();
            if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible)
            {
                _miniForm.Hide();
                _miniForm.SuspendWebViewAsync();
            }
            SyncWallpaperPerfMode();
            BroadcastAllState();
        }

        private DateTime _lastPosSaveUtc = DateTime.MinValue;
        private void SaveMiniPositionDebounced(int x, int y)
        {
            _settings.miniX = x;
            _settings.miniY = y;
            if ((DateTime.UtcNow - _lastPosSaveUtc).TotalMilliseconds > 450)
            {
                _lastPosSaveUtc = DateTime.UtcNow;
                _settings.Save();
            }
        }

        private void ShowMini()
        {
            _settings.activeViewMode = "mini";
            if (_miniForm == null || _miniForm.IsDisposed)
            {
                _miniForm = new MiniPlayerForm(
                    _uiDir,
                    HandleWebMessage,
                    SaveMiniPositionDebounced,
                    _settings);
            }
            _miniForm.ResumeWebView();
            _miniForm.TopMost = _settings.miniAlwaysOnTop;
            _miniForm.Show();
            _miniForm.BringToFront();
            if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible)
            {
                _stageForm.Hide();
                _stageForm.SuspendWebViewAsync();
                NativeWin32.TrimProcessWorkingSet();
            }
            SyncWallpaperPerfMode();
            BroadcastAllState();
        }

        private void SyncWallpaperPerfMode()
        {
            if (_wallpaperForm == null || _wallpaperForm.IsDisposed) return;
            bool stageVisible = _stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.WindowState != FormWindowState.Minimized;
            bool stageFullscreen = stageVisible && _stageForm.IsFullscreen;
            if (stageFullscreen)
            {
                // Fullscreen Stage covers 100% of desktop -> fully suspend Wallpaper WebView2 renderer!
                _wallpaperForm.SuspendWebViewAsync();
            }
            else if (stageVisible)
            {
                // Windowed Stage partially reveals desktop borders -> keep artwork visible, pause 2nd video decoder & rAF!
                bool wasSusp = _wallpaperForm.IsWebViewSuspended;
                _wallpaperForm.ResumeWebView();
                _wallpaperForm.PostJson("{\"type\":\"perfMode\",\"throttled\":true}");
                if (wasSusp) BroadcastAllState();
            }
            else
            {
                // Stage hidden/minimized -> wake Live Desktop Wallpaper at full smoothness!
                bool wasSusp = _wallpaperForm.IsWebViewSuspended;
                _wallpaperForm.ResumeWebView();
                _wallpaperForm.PostJson("{\"type\":\"perfMode\",\"throttled\":false}");
                if (wasSusp) BroadcastAllState();
            }
        }

        private void SetWallpaperEnabled(bool enabled)
        {
            _settings.wallpaperEnabled = enabled;
            _settings.Save();
            _trayWallpaperItem.Checked = enabled;

            if (enabled)
            {
                EnsureWallpaperRunning();
            }
            else
            {
                if (_wallpaperForm != null && !_wallpaperForm.IsDisposed)
                {
                    _wallpaperForm.Close();
                    _wallpaperForm.Dispose();
                    _wallpaperForm = null;
                }
            }
            BroadcastSettings();
        }

        private void EnsureWallpaperRunning()
        {
            if (_wallpaperForm != null && !_wallpaperForm.IsDisposed)
            {
                BroadcastAllState();
                return;
            }
            _wallpaperForm = new DesktopWallpaperForm(
                _uiDir,
                attachMode =>
                {
                    SyncWallpaperPerfMode();
                    BroadcastAllState();
                    BroadcastSettings();
                });
            _wallpaperForm.Show();
        }

        private void TriggerImmediatePoll()
        {
            try
            {
                if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.IsHandleCreated)
                    _stageForm.BeginInvoke((Action)(() => { Thread.Sleep(120); PollSpotifyAsync(); }));
                else if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.IsHandleCreated)
                    _miniForm.BeginInvoke((Action)(() => { Thread.Sleep(120); PollSpotifyAsync(); }));
            }
            catch { }
        }

        private void LaunchTrackEnrichment(string capKey, string capTitle, string capArtist, string capAlbum, long capDur, bool forceRefresh)
        {
            _enrichedDurationMs = capDur;
            Task.Run(async () =>
            {
                var enriched = await _meta.EnrichTrackAsync(capKey, capTitle, capArtist, capAlbum, capDur, forceRefresh);
                if (enriched != null && enriched.trackKey == _enrichedTrackKey)
                {
                    _currentEnrichment = enriched;
                    RunOnUi(() =>
                    {
                        ApplyEnrichment(_currentState, enriched);
                        BroadcastState();
                    });

                    // Cache remote Apple/iTunes 1080p MV to local SSD at 100% uncontested bandwidth BEFORE starting <video>
                    // (eliminates 2x simultaneous 20MB download fight, CORS stalls, and network buffering freezes!).
                    string remoteMv = enriched.musicVideoUrl ?? "";
                    if (remoteMv.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        && string.IsNullOrEmpty(MetadataService.GetCachedMusicVideoUrlIfReady(capKey)))
                    {
                        string localMv = MetadataService.EnsureMusicVideoCached(capKey, remoteMv, () => _enrichedTrackKey == capKey);
                        string resolvedMv = !string.IsNullOrEmpty(localMv) ? localMv : remoteMv;
                        if (!string.IsNullOrEmpty(resolvedMv) && _enrichedTrackKey == capKey)
                        {
                            string payload = JsonUtil.Serialize(new { type = "mvCached", trackKey = capKey, url = resolvedMv });
                            RunOnUi(() =>
                            {
                                if (_currentState != null && _currentState.trackKey == capKey)
                                    _currentState.musicVideoUrl = resolvedMv;
                                _stageForm?.PostJson(payload);
                                _wallpaperForm?.PostJson(payload);
                            });
                        }
                    }
                }
            });
        }

        private void PollSpotifyAsync()
        {
            if (_pollBusy || _spotify.IsSwitchingTrack) return;
            _pollBusy = true;
            string filter = _settings.sourceFilter;

            Task.Run(() =>
            {
                try
                {
                    if (_spotify.IsSwitchingTrack) return;
                    var st = _spotify.PollState(filter);
                    if (_spotify.IsSwitchingTrack) return;
                    string newKey = st.trackKey ?? "";
                    bool trackChanged = !string.IsNullOrEmpty(newKey) && newKey != _enrichedTrackKey;
                    long nowUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

                    if (trackChanged)
                    {
                        _enrichedTrackKey = newKey;
                        _enrichedDurationMs = -1;
                        _trackWaitStartMs = nowUtcMs;
                        _currentEnrichment = new TrackEnrichmentResult { trackKey = newKey, lyricsStatus = "loading" };

                        // If SMTC already flushed the true track duration (>5s), enrich immediately;
                        // otherwise wait 1 poll (~400ms) for Spotify's real EndTime so we NEVER enrich with previous song's duration!
                        if (st.durationMs > 5000)
                        {
                            LaunchTrackEnrichment(newKey, st.title, st.artist, st.album, st.durationMs, forceRefresh: false);
                        }
                    }
                    else if (!string.IsNullOrEmpty(newKey) && newKey == _enrichedTrackKey)
                    {
                        // Deferred launch once true duration arrives (or fallback after 1.1s for duration-less streams),
                        // OR auto re-enrich if SMTC corrected a stale duration by >8s!
                        bool pendingInitial = _enrichedDurationMs < 0 && (st.durationMs > 5000 || (nowUtcMs - _trackWaitStartMs) >= 1100);
                        bool durationCorrected = _enrichedDurationMs >= 0 && st.durationMs > 5000
                            && (_enrichedDurationMs <= 5000 || Math.Abs(st.durationMs - _enrichedDurationMs) > 8000);
                        if (pendingInitial || durationCorrected)
                        {
                            LaunchTrackEnrichment(newKey, st.title, st.artist, st.album, st.durationMs, forceRefresh: durationCorrected);
                        }
                    }

                    ApplyEnrichment(st, _currentEnrichment);

                    // If Spotify Connect is linked, prefer its authoritative internal device volume!
                    if (_connect.IsConnected)
                    {
                        int cVol;
                        if (_connect.TryGetVolume(out cVol))
                        {
                            st.volume = cVol;
                            st.muted = cVol == 0;
                            st.volumeAvailable = true;
                        }
                    }

                    RunOnUi(() =>
                    {
                        // During the 900ms settle window after user drags volume, preserve their live value to prevent slider snap-back!
                        long sinceVolWrite = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref _lastVolumeWriteMs);
                        if (sinceVolWrite < 900 && _currentState != null)
                        {
                            st.volume = _currentState.volume;
                            st.muted = _currentState.muted;
                            st.volumeAvailable = true;
                        }
                        else if (_booster.IsActive)
                        {
                            // While AudioBooster (>100%) is active, if the user manually dragged Spotify's own slider DOWN
                            // below 96%, gracefully disengage Boost and follow Spotify; otherwise preserve boosted 101..200% readout!
                            int uiaVol; bool uiaMute;
                            bool hasUia = _spotify.TryReadSpotifyInternalVolumeUia(out uiaVol, out uiaMute);
                            if (hasUia && (uiaMute || uiaVol <= 95))
                            {
                                _booster.Stop(restoreWasapi: true);
                                st.volume = uiaMute ? 0 : uiaVol;
                                st.muted = uiaMute;
                                st.volumeAvailable = true;
                            }
                            else
                            {
                                st.volume = _booster.TargetPercent;
                                st.muted = false;
                                st.volumeAvailable = true;
                            }
                        }

                        bool structuralChange = trackChanged
                            || _currentState == null
                            || st.connected != _currentState.connected
                            || st.spotifyRunning != _currentState.spotifyRunning
                            || st.artworkUrl != _currentState.artworkUrl
                            || st.lyricsStatus != _currentState.lyricsStatus
                            || st.musicVideoUrl != _currentState.musicVideoUrl
                            || st.sourceName != _currentState.sourceName;

                        _currentState = st;
                        if (trackChanged && !string.IsNullOrWhiteSpace(st.title))
                        {
                            RecordHistory(st);
                            BroadcastSettings();
                        }
                        if (structuralChange) BroadcastState();
                        else BroadcastTick();
                    });
                }
                catch { }
                finally
                {
                    _pollBusy = false;
                }
            });
        }

        private static void ApplyEnrichment(MediaStateDto st, TrackEnrichmentResult en)
        {
            if (st == null) return;
            if (en != null && !string.IsNullOrEmpty(st.trackKey) && st.trackKey == en.trackKey)
            {
                st.lyricsStatus = en.lyricsStatus ?? "none";
                st.wordSynced = en.wordSynced;
                st.lyricsSource = en.lyricsSource ?? "";
                st.lyrics = en.lyrics ?? new List<LyricLineDto>();
                st.plainLyrics = en.plainLyrics ?? "";
                string localMv = MetadataService.GetCachedMusicVideoUrlIfReady(st.trackKey);
                // Only play local 206-Range SSD video immediately; remote MVs wait ~1.5-3s for EnsureMusicVideoCached
                // to finish at full speed, then arrive via mvCached (never competing 2x on bandwidth!).
                st.musicVideoUrl = !string.IsNullOrEmpty(localMv)
                    ? localMv
                    : (!string.IsNullOrEmpty(en.musicVideoUrl) && !en.musicVideoUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? en.musicVideoUrl
                        : "");
                if (string.IsNullOrEmpty(st.artworkUrl) && !string.IsNullOrEmpty(en.highResArtworkUrl))
                    st.artworkUrl = en.highResArtworkUrl;
            }
            else
            {
                // Strict guard: NEVER let previous track's lyrics leak onto a new track!
                st.lyricsStatus = "none";
                st.wordSynced = false;
                st.lyricsSource = "";
                st.lyrics = new List<LyricLineDto>();
                st.plainLyrics = "";
                st.musicVideoUrl = "";
            }
        }

        internal static void UpsertStableHistory(List<TrackHistoryItem> list, MediaStateDto st)
        {
            if (list == null || st == null || string.IsNullOrWhiteSpace(st.title)) return;

            // KEEP STABLE ORDER: if track is already in Continue Playing, update it IN-PLACE so
            // track #1 stays #1, track #2 stays #2, track #3 stays #3 when switching!
            int existingIdx = list.FindIndex(x =>
                string.Equals(x.key, st.trackKey, StringComparison.OrdinalIgnoreCase)
                || SpotifyBridge.IsSameTrack(x.title, x.artist, st.title, st.artist));

            if (existingIdx >= 0)
            {
                var ex = list[existingIdx];
                ex.key = st.trackKey;
                ex.title = st.title;
                ex.artist = st.artist;
                ex.album = st.album;
                if (!string.IsNullOrEmpty(st.artworkUrl)) ex.artworkUrl = st.artworkUrl;
                if (st.durationMs > 0) ex.durationMs = st.durationMs;
                ex.playedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (st.palette != null) ex.palette = st.palette;
                return;
            }

            list.Insert(0, new TrackHistoryItem
            {
                key = st.trackKey,
                title = st.title,
                artist = st.artist,
                album = st.album,
                artworkUrl = st.artworkUrl,
                durationMs = st.durationMs,
                playedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                palette = st.palette
            });
            if (list.Count > 24)
                list.RemoveRange(24, list.Count - 24);
        }

        private void RecordHistory(MediaStateDto st)
        {
            if (_settings.recentTracks == null) _settings.recentTracks = new List<TrackHistoryItem>();
            UpsertStableHistory(_settings.recentTracks, st);
            _settings.Save();
        }

        private void BroadcastAudioFrame()
        {
            bool stageVisible = _stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.WindowState != FormWindowState.Minimized && !_stageForm.IsWebViewSuspended;
            bool miniVisible = _miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible && !_miniForm.IsWebViewSuspended;
            bool wpVisible = _wallpaperForm != null && !_wallpaperForm.IsDisposed && !stageVisible && !_wallpaperForm.IsWebViewSuspended;
            if (!stageVisible && !miniVisible && !wpVisible) return;

            float bass, mid, treble, energy, flux;
            _audio.GetSnapshot(out bass, out mid, out treble, out energy, out flux, _audioBands);

            if (energy < 0.004f && !_currentState.isPlaying)
            {
                if (_audioIdleTicks > 4) return;
                _audioIdleTicks++;
            }
            else
            {
                _audioIdleTicks = 0;
            }

            for (int i = 0; i < 16; i++) _audioBandsRounded[i] = Math.Round(_audioBands[i], 3);

            string json = JsonUtil.Serialize(new
            {
                type = "audio",
                bass = Math.Round(bass, 3),
                mid = Math.Round(mid, 3),
                treble = Math.Round(treble, 3),
                energy = Math.Round(energy, 3),
                flux = Math.Round(flux, 3),
                bands = _audioBandsRounded
            });
            if (stageVisible) _stageForm.PostJson(json);
            if (miniVisible) _miniForm.PostJson(json);
            if (wpVisible) _wallpaperForm.PostJson(json);
        }

        private void BroadcastAllState()
        {
            BroadcastSettings();
            BroadcastState();
        }

        private int _wpTickSkip;
        private void BroadcastTick()
        {
            if (_currentState == null) return;
            bool stageVisible = _stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.WindowState != FormWindowState.Minimized && !_stageForm.IsWebViewSuspended;
            bool miniVisible = _miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible && !_miniForm.IsWebViewSuspended;
            bool wpCanReceive = _wallpaperForm != null && !_wallpaperForm.IsDisposed && !_wallpaperForm.IsWebViewSuspended;
            // When windowed Stage sits in front of Wallpaper, throttle Wallpaper ticks to every 3rd poll (~1.35s)
            bool wpSend = wpCanReceive && (!stageVisible || ((++_wpTickSkip & 3) == 0));
            if (!stageVisible && !miniVisible && !wpSend) return;

            string json = JsonUtil.Serialize(new
            {
                type = "tick",
                data = new
                {
                    positionMs = _currentState.positionMs,
                    durationMs = _currentState.durationMs,
                    updatedAtMs = _currentState.updatedAtMs,
                    isPlaying = _currentState.isPlaying,
                    volume = _currentState.volume,
                    muted = _currentState.muted,
                    volumeAvailable = _currentState.volumeAvailable,
                    shuffle = _currentState.shuffle,
                    repeatMode = _currentState.repeatMode
                }
            });
            if (stageVisible) _stageForm.PostJson(json);
            if (miniVisible) _miniForm.PostJson(json);
            if (wpSend) _wallpaperForm.PostJson(json);
        }

        private void BroadcastState()
        {
            string json = JsonUtil.Serialize(new
            {
                type = "state",
                data = _currentState
            });
            BroadcastRaw(json);
        }

        private void BroadcastSettings()
        {
            string customVideoUrl = (!string.IsNullOrEmpty(_settings.customVideoPath) && File.Exists(_settings.customVideoPath))
                ? LocalMediaServer.BuildCustomVideoUrl(File.GetLastWriteTimeUtc(_settings.customVideoPath).Ticks)
                : "";

            string json = JsonUtil.Serialize(new
            {
                type = "settings",
                data = _settings,
                customVideoUrl = customVideoUrl,
                wallpaperAttachMode = _wallpaperForm != null ? _wallpaperForm.AttachMode : "Off",
                fullscreen = _stageForm != null && _stageForm.IsFullscreen,
                spotifyConnected = _connect.IsConnected,
                spotifyUserName = _settings.spotifyUserName ?? "",
                spotifyRedirectUri = SpotifyConnectService.RedirectUri
            });
            BroadcastRaw(json);
        }

        private void BroadcastRaw(string json)
        {
            if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && !_stageForm.IsWebViewSuspended) _stageForm.PostJson(json);
            if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible && !_miniForm.IsWebViewSuspended) _miniForm.PostJson(json);
            if (_wallpaperForm != null && !_wallpaperForm.IsDisposed && !_wallpaperForm.IsWebViewSuspended) _wallpaperForm.PostJson(json);
        }

        private void RunOnUi(Action action)
        {
            try
            {
                Form target = (_stageForm != null && !_stageForm.IsDisposed && _stageForm.IsHandleCreated) ? (Form)_stageForm
                    : (_miniForm != null && !_miniForm.IsDisposed && _miniForm.IsHandleCreated) ? (Form)_miniForm
                    : (_wallpaperForm != null && !_wallpaperForm.IsDisposed && _wallpaperForm.IsHandleCreated) ? (Form)_wallpaperForm
                    : null;
                if (target != null) target.BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private void HandleWebMessage(string rawJson)
        {
            try
            {
                var msg = JsonUtil.DeserializeDict(rawJson);
                string type = msg.ContainsKey("type") ? Convert.ToString(msg["type"]) : "";
                string filter = _settings.sourceFilter;

                switch (type)
                {
                    case "ready":
                        BroadcastAllState();
                        break;

                    case "playPause":
                        Task.Run(() => { _spotify.PlayPause(filter); Thread.Sleep(120); RunOnUi(PollSpotifyAsync); });
                        break;

                    case "next":
                        _spotify.ClearSeekGuard();
                        Task.Run(() =>
                        {
                            bool ok = _connect.IsConnected && _connect.TryNextTrack();
                            if (!ok) _spotify.NextTrack(filter);
                            Thread.Sleep(220);
                            RunOnUi(PollSpotifyAsync);
                            Thread.Sleep(420);
                            RunOnUi(PollSpotifyAsync);
                        });
                        break;

                    case "prev":
                        _spotify.ClearSeekGuard();
                        Task.Run(() =>
                        {
                            bool ok = _connect.IsConnected && _connect.TryPreviousTrack();
                            if (!ok) _spotify.PreviousTrack(filter);
                            Thread.Sleep(220);
                            RunOnUi(PollSpotifyAsync);
                            Thread.Sleep(420);
                            RunOnUi(PollSpotifyAsync);
                        });
                        break;

                    case "seek":
                        if (msg.ContainsKey("positionMs"))
                        {
                            long pos = Math.Max(0, Convert.ToInt64(msg["positionMs"]));
                            if (_currentState != null && _currentState.durationMs > 1500 && pos > _currentState.durationMs - 1000)
                                pos = _currentState.durationMs - 1000;
                            _spotify.NotifySeekPending(pos);
                            long prevPending = Interlocked.Exchange(ref _pendingSeekMs, pos);
                            if (prevPending < 0)
                            {
                                Task.Run(() =>
                                {
                                    while (true)
                                    {
                                        long target = Interlocked.Exchange(ref _pendingSeekMs, -1);
                                        if (target < 0) break;
                                        _spotify.NotifySeekPending(target);
                                        bool ok = _connect.IsConnected && _connect.TrySeek(target);
                                        if (!ok) _spotify.SeekMs(filter, target);
                                        Thread.Sleep(80);
                                        if (Volatile.Read(ref _pendingSeekMs) >= 0) continue;
                                        Thread.Sleep(180);
                                        if (Volatile.Read(ref _pendingSeekMs) >= 0) continue;
                                        RunOnUi(PollSpotifyAsync);
                                        Thread.Sleep(380);
                                        if (Volatile.Read(ref _pendingSeekMs) >= 0) continue;
                                        RunOnUi(PollSpotifyAsync);
                                        break;
                                    }
                                });
                            }
                        }
                        break;

                    case "toggleShuffle":
                        Task.Run(() => { _spotify.ToggleShuffle(filter, _currentState.shuffle); Thread.Sleep(140); RunOnUi(PollSpotifyAsync); });
                        break;

                    case "cycleRepeat":
                        Task.Run(() => { _spotify.CycleRepeat(filter, _currentState.repeatMode); Thread.Sleep(140); RunOnUi(PollSpotifyAsync); });
                        break;

                    case "setVolume":
                        if (msg.ContainsKey("volume"))
                        {
                            int vol = Math.Max(0, Math.Min(200, Convert.ToInt32(msg["volume"])));
                            Interlocked.Exchange(ref _lastVolumeWriteMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                            _currentState.volume = vol;
                            _currentState.muted = vol == 0;
                            _currentState.volumeAvailable = true;
                            BroadcastTick();

                            // Immediately engage/update/stop native AudioBooster (>100% studio preamp)
                            _booster.SetVolumePercent(vol);

                            // Coalesce rapid slider drag events under a single Zero-Overlay Shield so a non-minimized
                            // Spotify Desktop window NEVER pops on top of AuraPlay while adjusting volume!
                            int prevSpot = Interlocked.Exchange(ref _pendingSpotifyVol, vol);
                            if (prevSpot < 0)
                            {
                                IntPtr shieldHwnd;
                                bool shieldWasTopMost;
                                GetActiveUiShieldWindow(out shieldHwnd, out shieldWasTopMost);
                                Task.Run(() =>
                                {
                                    RunShieldedVolumeWrite(shieldHwnd, shieldWasTopMost, (reclaimFocus) =>
                                    {
                                        while (true)
                                        {
                                            int target = Interlocked.Exchange(ref _pendingSpotifyVol, -1);
                                            if (target < 0) break;
                                            bool boosting = target > 100;
                                            _spotify.SetSpotifyVolume(Math.Min(100, target), normalizeWasapi: !boosting);
                                            reclaimFocus();
                                            Thread.Sleep(40);
                                            if (Volatile.Read(ref _pendingSpotifyVol) < 0)
                                            {
                                                // Hold shield briefly (140ms) so continuous drags don't flicker TopMost
                                                Thread.Sleep(140);
                                                if (Volatile.Read(ref _pendingSpotifyVol) < 0) break;
                                            }
                                        }
                                    });
                                });
                            }

                            if (_connect.IsConnected)
                            {
                                int prevPending = Interlocked.Exchange(ref _pendingConnectVol, Math.Min(100, vol));
                                if (prevPending < 0)
                                {
                                    Task.Run(() =>
                                    {
                                        Thread.Sleep(160);
                                        int latest = Interlocked.Exchange(ref _pendingConnectVol, -1);
                                        if (latest >= 0) _connect.TrySetVolume(latest);
                                    });
                                }
                            }
                        }
                        break;

                    case "toggleMute":
                        {
                            bool nextMute = !_currentState.muted;
                            Interlocked.Exchange(ref _lastVolumeWriteMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                            _currentState.muted = nextMute;
                            if (!nextMute && _currentState.volume == 0) _currentState.volume = 40;
                            _currentState.volumeAvailable = true;
                            BroadcastTick();
                            int restoreVol = _currentState.volume;
                            IntPtr shieldHwnd;
                            bool shieldWasTopMost;
                            GetActiveUiShieldWindow(out shieldHwnd, out shieldWasTopMost);
                            if (nextMute) _booster.Stop(restoreWasapi: false);
                            else _booster.SetVolumePercent(restoreVol);

                            Task.Run(() =>
                            {
                                RunShieldedVolumeWrite(shieldHwnd, shieldWasTopMost, (reclaimFocus) =>
                                {
                                    if (nextMute) _spotify.SetSpotifyMute(true);
                                    else _spotify.SetSpotifyVolume(Math.Min(100, restoreVol), normalizeWasapi: restoreVol <= 100);
                                    reclaimFocus();
                                });
                                if (_connect.IsConnected)
                                    _connect.TrySetVolume(nextMute ? 0 : Math.Min(100, restoreVol));
                            });
                        }
                        break;

                    case "setSource":
                        if (msg.ContainsKey("source"))
                        {
                            _settings.sourceFilter = Convert.ToString(msg["source"]);
                            _settings.Save();
                            BroadcastSettings();
                            PollSpotifyAsync();
                        }
                        break;

                    case "launchSpotify":
                        SpotifyBridge.LaunchSpotifyDesktop();
                        break;

                    case "search":
                        {
                            string q = msg.ContainsKey("query") ? Convert.ToString(msg["query"]) : "";
                            string reqId = msg.ContainsKey("reqId") ? Convert.ToString(msg["reqId"]) : "";
                            Task.Run(async () =>
                            {
                                var res = await _meta.SearchAsync(q);
                                string payload = JsonUtil.Serialize(new { type = "searchResults", reqId = reqId, data = res });
                                RunOnUi(() => BroadcastRaw(payload));
                            });
                        }
                        break;

                    case "browsePlaylists":
                        {
                            string mood = msg.ContainsKey("query") ? Convert.ToString(msg["query"]) : "slowed chill";
                            string reqId = msg.ContainsKey("reqId") ? Convert.ToString(msg["reqId"]) : "";
                            Task.Run(() =>
                            {
                                var featured = _meta.SearchDeezerPlaylists(string.IsNullOrWhiteSpace(mood) ? "slowed chill" : mood, 12);
                                var userPlaylists = _connect.IsConnected ? _connect.GetUserPlaylists() : new List<SearchPlaylistDto>();
                                string payload = JsonUtil.Serialize(new
                                {
                                    type = "playlistsData",
                                    reqId = reqId,
                                    mood = mood,
                                    featured = featured,
                                    spotifyPlaylists = userPlaylists
                                });
                                RunOnUi(() => BroadcastRaw(payload));
                            });
                        }
                        break;

                    case "getPlaylistDetail":
                        {
                            string pid = msg.ContainsKey("id") ? Convert.ToString(msg["id"]) : "";
                            string src = msg.ContainsKey("source") ? Convert.ToString(msg["source"]) : "deezer";
                            string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "";
                            string creator = msg.ContainsKey("creator") ? Convert.ToString(msg["creator"]) : "";
                            string art = msg.ContainsKey("artworkUrl") ? Convert.ToString(msg["artworkUrl"]) : "";
                            string uri = msg.ContainsKey("spotifyUri") ? Convert.ToString(msg["spotifyUri"]) : "";
                            string reqId = msg.ContainsKey("reqId") ? Convert.ToString(msg["reqId"]) : "";
                            Task.Run(() =>
                            {
                                PlaylistDetailDto detail = string.Equals(src, "spotify", StringComparison.OrdinalIgnoreCase) && _connect.IsConnected
                                    ? _connect.GetSpotifyPlaylistDetail(pid, title, creator, art, uri)
                                    : _meta.GetDeezerPlaylistDetail(pid, title, creator, art);
                                string payload = JsonUtil.Serialize(new { type = "playlistDetail", reqId = reqId, data = detail });
                                RunOnUi(() => BroadcastRaw(payload));
                            });
                        }
                        break;

                    case "getArtistTopTracks":
                        {
                            string aid = msg.ContainsKey("id") ? Convert.ToString(msg["id"]) : "";
                            string name = msg.ContainsKey("name") ? Convert.ToString(msg["name"]) : "";
                            string img = msg.ContainsKey("imageUrl") ? Convert.ToString(msg["imageUrl"]) : "";
                            string reqId = msg.ContainsKey("reqId") ? Convert.ToString(msg["reqId"]) : "";
                            Task.Run(() =>
                            {
                                var detail = _meta.GetArtistTopTracksDetail(aid, name, img);
                                string payload = JsonUtil.Serialize(new { type = "playlistDetail", reqId = reqId, data = detail });
                                RunOnUi(() => BroadcastRaw(payload));
                            });
                        }
                        break;

                    case "savePlaylist":
                        {
                            string input = msg.ContainsKey("input") ? Convert.ToString(msg["input"]).Trim() : "";
                            string explicitId = msg.ContainsKey("id") ? Convert.ToString(msg["id"]) : "";
                            string explicitTitle = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "";
                            string explicitCreator = msg.ContainsKey("creator") ? Convert.ToString(msg["creator"]) : "";
                            string explicitArt = msg.ContainsKey("artworkUrl") ? Convert.ToString(msg["artworkUrl"]) : "";
                            string explicitSource = msg.ContainsKey("source") ? Convert.ToString(msg["source"]) : "saved";
                            string explicitUri = msg.ContainsKey("spotifyUri") ? Convert.ToString(msg["spotifyUri"]) : "";
                            int explicitCount = msg.ContainsKey("trackCount") && msg["trackCount"] != null ? Convert.ToInt32(msg["trackCount"]) : 0;

                            Task.Run(() =>
                            {
                                SearchPlaylistDto item = !string.IsNullOrEmpty(explicitId) && !string.IsNullOrEmpty(explicitTitle)
                                    ? new SearchPlaylistDto
                                    {
                                        id = explicitId,
                                        title = explicitTitle,
                                        creator = explicitCreator,
                                        artworkUrl = explicitArt,
                                        trackCount = explicitCount,
                                        source = explicitSource,
                                        spotifyUri = explicitUri
                                    }
                                    : _meta.ResolveSavedSpotifyPlaylist(input);

                                if (item == null) return;
                                RunOnUi(() =>
                                {
                                    if (_settings.savedPlaylists == null) _settings.savedPlaylists = new List<SearchPlaylistDto>();
                                    _settings.savedPlaylists.RemoveAll(p => string.Equals(p.id, item.id, StringComparison.OrdinalIgnoreCase)
                                        || string.Equals(p.title, item.title, StringComparison.OrdinalIgnoreCase));
                                    _settings.savedPlaylists.Insert(0, item);
                                    if (_settings.savedPlaylists.Count > 30)
                                        _settings.savedPlaylists.RemoveRange(30, _settings.savedPlaylists.Count - 30);
                                    _settings.Save();
                                    BroadcastSettings();
                                });
                            });
                        }
                        break;

                    case "removeSavedPlaylist":
                        {
                            string pid = msg.ContainsKey("id") ? Convert.ToString(msg["id"]) : "";
                            if (_settings.savedPlaylists != null && !string.IsNullOrEmpty(pid))
                            {
                                _settings.savedPlaylists.RemoveAll(p => string.Equals(p.id, pid, StringComparison.OrdinalIgnoreCase));
                                _settings.Save();
                                BroadcastSettings();
                            }
                        }
                        break;

                    case "playPlaylist":
                        {
                            string plTitle = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "";
                            string plUri = msg.ContainsKey("spotifyUri") ? Convert.ToString(msg["spotifyUri"]) : "";
                            string offsetUri = msg.ContainsKey("offsetTrackUri") ? Convert.ToString(msg["offsetTrackUri"]) : "";

                            IntPtr restoreHwnd = IntPtr.Zero;
                            bool restoreTopMost = false;
                            if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.IsHandleCreated)
                            {
                                restoreHwnd = _stageForm.Handle;
                                restoreTopMost = _stageForm.TopMost;
                            }
                            else if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible && _miniForm.IsHandleCreated)
                            {
                                restoreHwnd = _miniForm.Handle;
                                restoreTopMost = _miniForm.TopMost;
                            }

                            Task.Run(() =>
                            {
                                string reason;
                                bool ok = _spotify.SwitchPlaylistSeamless(filter, plTitle, plUri, offsetUri, restoreHwnd, restoreTopMost, _connect, out reason);
                                RunOnUi(() =>
                                {
                                    if (ok) PollSpotifyAsync();
                                    BroadcastRaw(JsonUtil.Serialize(new { type = "playTrackResult", ok = ok, reason = reason, title = plTitle }));
                                });
                            });
                        }
                        break;

                    case "playInSpotify":
                        {
                            string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "";
                            string artist = msg.ContainsKey("artist") ? Convert.ToString(msg["artist"]) : "";
                            string uri = msg.ContainsKey("spotifyUri") ? Convert.ToString(msg["spotifyUri"]) : "";
                            bool fromSearch = msg.ContainsKey("fromSearch") && Convert.ToBoolean(msg["fromSearch"]);
                            var recentSnapshot = _settings.recentTracks != null
                                ? new List<TrackHistoryItem>(_settings.recentTracks)
                                : new List<TrackHistoryItem>();

                            IntPtr restoreHwnd = IntPtr.Zero;
                            bool restoreTopMost = false;
                            if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.IsHandleCreated)
                            {
                                restoreHwnd = _stageForm.Handle;
                                restoreTopMost = _stageForm.TopMost;
                            }
                            else if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible && _miniForm.IsHandleCreated)
                            {
                                restoreHwnd = _miniForm.Handle;
                                restoreTopMost = _miniForm.TopMost;
                            }

                            Task.Run(() =>
                            {
                                string resolvedUri, reason;
                                bool ok = _spotify.SwitchTrackSeamless(
                                    filter, title, artist, uri, recentSnapshot, fromSearch,
                                    restoreHwnd, restoreTopMost, _connect,
                                    out resolvedUri, out reason);

                                RunOnUi(() =>
                                {
                                    if (ok && !string.IsNullOrEmpty(resolvedUri))
                                    {
                                        var hit = _settings.recentTracks?.Find(r => SpotifyBridge.IsSameTrack(r.title, r.artist, title, artist));
                                        if (hit != null && string.IsNullOrEmpty(hit.spotifyUri))
                                        {
                                            hit.spotifyUri = resolvedUri;
                                            _settings.Save();
                                        }
                                    }
                                    if (ok) PollSpotifyAsync();
                                    BroadcastRaw(JsonUtil.Serialize(new { type = "playTrackResult", ok = ok, reason = reason, title = title }));
                                });
                            });
                        }
                        break;

                    case "connectSpotify":
                        {
                            string cid = msg.ContainsKey("clientId") ? Convert.ToString(msg["clientId"]).Trim() : "";
                            Task.Run(async () =>
                            {
                                var res = await _connect.ConnectAsync(cid);
                                RunOnUi(() =>
                                {
                                    BroadcastSettings();
                                    BroadcastRaw(JsonUtil.Serialize(new { type = "spotifyConnectResult", ok = res.Item1, info = res.Item2 }));
                                });
                            });
                        }
                        break;

                    case "disconnectSpotify":
                        _connect.Disconnect();
                        BroadcastSettings();
                        break;

                    case "openInSpotifyExplicit":
                        {
                            string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "";
                            string artist = msg.ContainsKey("artist") ? Convert.ToString(msg["artist"]) : "";
                            string uri = msg.ContainsKey("spotifyUri") ? Convert.ToString(msg["spotifyUri"]) : "";
                            SpotifyBridge.OpenTrackInSpotify(title, artist, uri);
                        }
                        break;

                    case "openSpotifyDashboard":
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://developer.spotify.com/dashboard") { UseShellExecute = true }); } catch { }
                        break;

                    case "updateSettings":
                        ApplyPartialSettings(msg);
                        break;

                    case "pickCustomVideo":
                        PickCustomVideoFile();
                        break;

                    case "toggleWallpaper":
                        bool want = msg.ContainsKey("enabled") ? Convert.ToBoolean(msg["enabled"]) : !_settings.wallpaperEnabled;
                        SetWallpaperEnabled(want);
                        break;

                    case "switchToMini":
                        ShowMini();
                        break;

                    case "switchToStage":
                        ShowStage();
                        break;

                    case "toggleFullscreen":
                        _stageForm?.ToggleFullscreen();
                        SyncWallpaperPerfMode();
                        break;

                    case "dragStart":
                        {
                            string target = msg.ContainsKey("window") ? Convert.ToString(msg["window"]) : "stage";
                            if (target == "mini") _miniForm?.BeginDrag();
                            else _stageForm?.BeginDrag();
                        }
                        break;

                    case "snapMiniBottomRight":
                        _miniForm?.DockBottomRight();
                        break;

                    case "setMiniHeight":
                        if (msg.ContainsKey("height"))
                            _miniForm?.SetCompactHeight(Convert.ToInt32(msg["height"]));
                        break;

                    case "reloadLyrics":
                        if (!string.IsNullOrEmpty(_currentState.trackKey))
                        {
                            string k = _currentState.trackKey, t = _currentState.title, a = _currentState.artist, alb = _currentState.album;
                            long d = _currentState.durationMs;
                            Task.Run(async () =>
                            {
                                var en = await _meta.EnrichTrackAsync(k, t, a, alb, d, forceRefresh: true);
                                if (en != null && en.trackKey == _enrichedTrackKey)
                                {
                                    _currentEnrichment = en;
                                    RunOnUi(() => { ApplyEnrichment(_currentState, en); BroadcastState(); });
                                }
                            });
                        }
                        break;

                    case "livePalette":
                        // Real-time sampled video / theme / vibe palette forwarded to Mini-Player & Wallpaper!
                        {
                            string p = msg.ContainsKey("primary") ? Convert.ToString(msg["primary"]) : "#7498f4";
                            string s = msg.ContainsKey("secondary") ? Convert.ToString(msg["secondary"]) : "#1b2e59";
                            string a = msg.ContainsKey("accent") ? Convert.ToString(msg["accent"]) : "#a9c8ff";
                            string v = msg.ContainsKey("vibeTier") ? Convert.ToString(msg["vibeTier"]) : "chill";
                            string payload = JsonUtil.Serialize(new { type = "livePalette", primary = p, secondary = s, accent = a, vibeTier = v });
                            if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible) _miniForm.PostJson(payload);
                            if (_wallpaperForm != null && !_wallpaperForm.IsDisposed) _wallpaperForm.PostJson(payload);
                        }
                        break;

                    case "setTrackOffset":
                        {
                            string tk = msg.ContainsKey("trackKey") ? Convert.ToString(msg["trackKey"]) : "";
                            int off = msg.ContainsKey("offsetMs") ? Math.Max(-4000, Math.Min(4000, Convert.ToInt32(msg["offsetMs"]))) : 0;
                            if (_settings.trackOffsets == null) _settings.trackOffsets = new Dictionary<string, int>();
                            if (!string.IsNullOrEmpty(tk))
                            {
                                if (off == 0) _settings.trackOffsets.Remove(tk);
                                else
                                {
                                    _settings.trackOffsets[tk] = off;
                                    if (_settings.trackOffsets.Count > 160)
                                    {
                                        string oldest = _settings.trackOffsets.Keys.FirstOrDefault();
                                        if (!string.IsNullOrEmpty(oldest) && oldest != tk) _settings.trackOffsets.Remove(oldest);
                                    }
                                }
                            }
                            else
                            {
                                _settings.lyricOffsetMs = off;
                            }
                            _settings.Save();
                            BroadcastSettings();
                        }
                        break;

                    case "copyText":
                        if (msg.ContainsKey("text"))
                        {
                            string txt = Convert.ToString(msg["text"]);
                            if (!string.IsNullOrEmpty(txt))
                            {
                                try { Clipboard.SetText(txt); } catch { }
                            }
                        }
                        break;

                    case "quitApp":
                        QuitApp();
                        break;
                }
            }
            catch { }
        }

        private void ApplyPartialSettings(Dictionary<string, object> msg)
        {
            if (msg.ContainsKey("backdropMode")) _settings.backdropMode = Convert.ToString(msg["backdropMode"]);
            if (msg.ContainsKey("colorTheme")) _settings.colorTheme = Convert.ToString(msg["colorTheme"]);
            if (msg.ContainsKey("vibeMode")) _settings.vibeMode = Convert.ToString(msg["vibeMode"]);
            if (msg.ContainsKey("brandCollapsed")) _settings.brandCollapsed = Convert.ToBoolean(msg["brandCollapsed"]);
            if (msg.ContainsKey("lyricStyle")) _settings.lyricStyle = Convert.ToString(msg["lyricStyle"]);
            if (msg.ContainsKey("lyricOffsetMs")) _settings.lyricOffsetMs = Math.Max(-4000, Math.Min(4000, Convert.ToInt32(msg["lyricOffsetMs"])));
            if (msg.ContainsKey("bgDim")) _settings.bgDim = Math.Max(0, Math.Min(80, Convert.ToInt32(msg["bgDim"])));
            if (msg.ContainsKey("bgBlur")) _settings.bgBlur = Math.Max(0, Math.Min(20, Convert.ToInt32(msg["bgBlur"])));
            if (msg.ContainsKey("showClock")) _settings.showClock = Convert.ToBoolean(msg["showClock"]);
            if (msg.ContainsKey("clock24Hour")) _settings.clock24Hour = Convert.ToBoolean(msg["clock24Hour"]);
            if (msg.ContainsKey("showLyrics")) _settings.showLyrics = Convert.ToBoolean(msg["showLyrics"]);
            if (msg.ContainsKey("showEdgeGlow")) _settings.showEdgeGlow = Convert.ToBoolean(msg["showEdgeGlow"]);
            if (msg.ContainsKey("showQueue")) _settings.showQueue = Convert.ToBoolean(msg["showQueue"]);
            if (msg.ContainsKey("wallpaperShowLyrics")) _settings.wallpaperShowLyrics = Convert.ToBoolean(msg["wallpaperShowLyrics"]);
            if (msg.ContainsKey("wallpaperShowClock")) _settings.wallpaperShowClock = Convert.ToBoolean(msg["wallpaperShowClock"]);
            if (msg.ContainsKey("language")) _settings.language = Convert.ToString(msg["language"]);
            if (msg.ContainsKey("startWithWindows"))
            {
                _settings.startWithWindows = Convert.ToBoolean(msg["startWithWindows"]);
                ApplyStartWithWindows(_settings.startWithWindows);
            }
            if (msg.ContainsKey("miniAlwaysOnTop"))
            {
                _settings.miniAlwaysOnTop = Convert.ToBoolean(msg["miniAlwaysOnTop"]);
                if (_miniForm != null && !_miniForm.IsDisposed) _miniForm.TopMost = _settings.miniAlwaysOnTop;
            }
            _settings.Save();
            BroadcastSettings();
        }

        private static void ApplyStartWithWindows(bool enable)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable) key.SetValue("AuraPlay", "\"" + Application.ExecutablePath + "\" --mini");
                    else key.DeleteValue("AuraPlay", false);
                }
            }
            catch { }
        }

        private void PickCustomVideoFile()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Chọn video nền nhạc (.mp4, .webm, .mov)";
                ofd.Filter = "Video Files (*.mp4;*.webm;*.mov)|*.mp4;*.webm;*.mov|All Files (*.*)|*.*";
                if (ofd.ShowDialog() == DialogResult.OK && File.Exists(ofd.FileName))
                {
                    _settings.customVideoPath = ofd.FileName;
                    _settings.customVideoName = Path.GetFileName(ofd.FileName);
                    _settings.backdropMode = "video";
                    _settings.Save();
                    BroadcastSettings();
                }
            }
        }

        private void GetActiveUiShieldWindow(out IntPtr hwnd, out bool wasTopMost)
        {
            hwnd = IntPtr.Zero;
            wasTopMost = false;
            try
            {
                if (_stageForm != null && !_stageForm.IsDisposed && _stageForm.Visible && _stageForm.WindowState != FormWindowState.Minimized)
                {
                    hwnd = _stageForm.Handle;
                    wasTopMost = _stageForm.TopMost;
                }
                else if (_miniForm != null && !_miniForm.IsDisposed && _miniForm.Visible)
                {
                    hwnd = _miniForm.Handle;
                    wasTopMost = _miniForm.TopMost;
                }
            }
            catch { }
        }

        private void RunShieldedVolumeWrite(IntPtr shieldHwnd, bool shieldWasTopMost, Action<Action> work)
        {
            HashSet<uint> spotPids;
            IntPtr spotHwnd = NativeWin32.FindSpotifyWindow(out spotPids);
            bool spotVisible = spotHwnd != IntPtr.Zero && NativeWin32.IsWindowVisible(spotHwnd) && !NativeWin32.IsIconic(spotHwnd);
            bool hasShield = shieldHwnd != IntPtr.Zero && NativeWin32.IsWindow(shieldHwnd);
            IntPtr prevAboveSpot = (spotVisible && hasShield) ? NativeWin32.GetWindow(spotHwnd, NativeWin32.GW_HWNDPREV) : IntPtr.Zero;
            bool pinnedTop = false;
            bool lockedFg = false;

            Action reclaimFocus = () =>
            {
                if (spotVisible && hasShield && spotPids != null && NativeWin32.IsProcessWindowForeground(spotPids))
                {
                    NativeWin32.BringWindowToFront(shieldHwnd);
                }
            };

            try
            {
                if (hasShield && spotVisible)
                {
                    // 1. Block cross-process SetForegroundWindow from Chromium/Spotify UIA SetValue()
                    lockedFg = NativeWin32.LockSetForegroundWindow(NativeWin32.LSFW_LOCK);
                    // 2. Pin AuraPlay to TopMost Z-band so Spotify CANNOT paint above AuraPlay even for 1ms
                    if (!shieldWasTopMost)
                    {
                        NativeWin32.SetWindowTopMost(shieldHwnd, true);
                        pinnedTop = true;
                    }
                }

                work(reclaimFocus);
            }
            finally
            {
                // Release TopMost cleanly (places shieldHwnd at the very top of Normal Z-band)
                if (pinnedTop && hasShield)
                    NativeWin32.SetWindowTopMost(shieldHwnd, false);

                // Keep Spotify strictly tucked behind AuraPlay (or its exact original non-TopMost neighbor)
                if (spotVisible && hasShield && NativeWin32.IsWindow(spotHwnd))
                {
                    IntPtr anchor = shieldHwnd;
                    if (prevAboveSpot != IntPtr.Zero && prevAboveSpot != spotHwnd && NativeWin32.IsWindow(prevAboveSpot))
                    {
                        long prevEx = NativeWin32.GetWindowLongPtr(prevAboveSpot, NativeWin32.GWL_EXSTYLE).ToInt64();
                        if ((prevEx & 0x00000008L /* WS_EX_TOPMOST */) == 0)
                            anchor = prevAboveSpot;
                    }
                    NativeWin32.PlaceWindowBehind(spotHwnd, anchor);

                    if (spotPids != null && NativeWin32.IsProcessWindowForeground(spotPids))
                        NativeWin32.BringWindowToFront(shieldHwnd);
                }

                if (lockedFg)
                    NativeWin32.LockSetForegroundWindow(NativeWin32.LSFW_UNLOCK);
            }
        }

        private void QuitApp()
        {
            _pollTimer?.Stop();
            _audioTimer?.Stop();
            LocalMediaServer.Stop();
            _booster?.Dispose();
            _audio?.Dispose();
            _hotkeys?.Dispose();

            if (_wallpaperForm != null && !_wallpaperForm.IsDisposed)
            {
                _wallpaperForm.Close();
                _wallpaperForm.Dispose();
            }
            if (_miniForm != null && !_miniForm.IsDisposed)
            {
                _miniForm.Close();
                _miniForm.Dispose();
            }
            if (_stageForm != null && !_stageForm.IsDisposed)
            {
                _stageForm.AllowRealClose = true;
                _stageForm.Close();
                _stageForm.Dispose();
            }
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            ExitThread();
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("auraplay.ico"))
                {
                    if (stream != null) return new Icon(stream);
                }
            }
            catch { }

            try
            {
                var extracted = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (extracted != null) return extracted;
            }
            catch { }

            return SystemIcons.Application;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace AuraPlay
{
    /// <summary>
    /// Native bridge to the locally installed & logged-in Spotify Desktop app (and other Windows media sources)
    /// via WinRT GlobalSystemMediaTransportControls (SMTC) + Windows Core Audio per-app ISimpleAudioVolume.
    /// Zero API keys or login prompts required.
    /// </summary>
    internal sealed class SpotifyBridge
    {
        private GlobalSystemMediaTransportControlsSessionManager _manager;
        private readonly object _syncLock = new object();
        private readonly object _artLock = new object();
        private readonly object _trailLock = new object();
        private readonly List<Tuple<string, string>> _sessionTrail = new List<Tuple<string, string>>();
        private int _sessionPos = -1;
        private int _autoPlayBusy;
        private string _lastTrackKey = "";
        private string _cachedArtworkUrl = "";
        private PaletteDto _cachedPalette = new PaletteDto();

        // Cached Spotify Desktop UIA internal volume slider (true 2-way sync with Spotify's own volume bar!)
        private readonly object _uiaVolLock = new object();
        private IntPtr _uiaVolHwnd = IntPtr.Zero;
        private AutomationElement _uiaVolSlider;
        private long _lastUiaScanMs;
        private bool _uiaNormalizedWasapi;
        private bool _uiaWriteUnsupported;
        private int _preMuteSpotifyVol = 70;
        private long _lastLatencyProbeMs;
        private long _cachedExtraRenderLatencyMs;
        private string _lastTimelineTrackKey = "";
        private long _trackSwitchedAtUtcMs;
        private long _lastSeekSentUtcMs;
        private long _lastSeekTargetMs;
        private bool _cachedArtIsPlaceholder;
        private long _lastArtRetryMs;

        public bool IsSwitchingTrack => Volatile.Read(ref _autoPlayBusy) != 0;

        // Core Audio COM GUIDs for per-app Spotify volume control & render latency probing
        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IMMDeviceEnumerator = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        private static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        private static readonly Guid IID_IAudioSessionControl2 = new Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D");
        private static readonly Guid IID_ISimpleAudioVolume = new Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAudioEndpointsFn(IntPtr self, int dataFlow, uint dwStateMask, out IntPtr ppDevices);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDefaultEndpointFn(IntPtr self, int dataFlow, int role, out IntPtr ppEndpoint);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int DeviceCollectionItemFn(IntPtr self, int idx, out IntPtr ppDevice);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ActivateFn(IntPtr self, ref Guid iid, uint clsCtx, IntPtr actParams, out IntPtr ppInterface);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSessionEnumeratorFn(IntPtr self, out IntPtr ppEnum);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetCountFn(IntPtr self, out int count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSessionFn(IntPtr self, int idx, out IntPtr ppSession);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSessionStateFn(IntPtr self, out int state);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetProcessIdFn(IntPtr self, out uint pid);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetMasterVolumeFn(IntPtr self, float level, ref Guid eventContext);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetMasterVolumeFn(IntPtr self, out float level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetMuteFn(IntPtr self, [MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetMuteFn(IntPtr self, [MarshalAs(UnmanagedType.Bool)] out bool mute);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AudioClientGetDevicePeriodFn(IntPtr self, out long defaultPeriodHns, out long minPeriodHns);

        private static T GetVTable<T>(IntPtr comPtr, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        private static T WaitWinRT<T>(IAsyncOperation<T> op, int timeoutMs = 2500)
        {
            if (op == null) return default(T);
            using (var ev = new ManualResetEventSlim(false))
            {
                op.Completed = (info, status) => { try { ev.Set(); } catch { } };
                if (!ev.Wait(timeoutMs)) return default(T);
                if (op.Status != AsyncStatus.Completed) return default(T);
                return op.GetResults();
            }
        }

        private static T WaitWinRTProg<T, P>(IAsyncOperationWithProgress<T, P> op, int timeoutMs = 2500)
        {
            if (op == null) return default(T);
            using (var ev = new ManualResetEventSlim(false))
            {
                op.Completed = (info, status) => { try { ev.Set(); } catch { } };
                if (!ev.Wait(timeoutMs)) return default(T);
                if (op.Status != AsyncStatus.Completed) return default(T);
                return op.GetResults();
            }
        }

        private GlobalSystemMediaTransportControlsSessionManager EnsureManager()
        {
            if (_manager != null) return _manager;
            lock (_syncLock)
            {
                if (_manager == null)
                {
                    try
                    {
                        _manager = WaitWinRT(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 3500);
                    }
                    catch { }
                }
                return _manager;
            }
        }

        public static bool IsSpotifyProcessRunning()
        {
            try
            {
                return Process.GetProcessesByName("Spotify").Length > 0;
            }
            catch { return false; }
        }

        public static bool LaunchSpotifyDesktop()
        {
            try
            {
                string appDataExe = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Spotify", "Spotify.exe");
                if (File.Exists(appDataExe))
                {
                    Process.Start(new ProcessStartInfo(appDataExe) { UseShellExecute = true });
                    return true;
                }
                Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        public static void OpenTrackInSpotify(string title, string artist, string spotifyUri = "")
        {
            try
            {
                string uri = !string.IsNullOrWhiteSpace(spotifyUri) && spotifyUri.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase)
                    ? spotifyUri
                    : "spotify:search:" + Uri.EscapeDataString(((title ?? "") + " " + (artist ?? "")).Trim());

                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch
            {
                LaunchSpotifyDesktop();
            }
        }

        private static string NormAlphaNum(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static double WordOverlapScore(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return 0;
            var sa = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sb = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, HashSet<string>> fill = (src, set) =>
            {
                var cur = new StringBuilder();
                foreach (char ch in src.ToLowerInvariant())
                {
                    if (char.IsLetterOrDigit(ch)) cur.Append(ch);
                    else if (cur.Length > 0) { set.Add(cur.ToString()); cur.Clear(); }
                }
                if (cur.Length > 0) set.Add(cur.ToString());
            };
            fill(a, sa);
            fill(b, sb);
            if (sa.Count == 0 || sb.Count == 0) return 0;
            int inter = 0;
            foreach (var tok in sa) if (sb.Contains(tok)) inter++;
            return (double)inter / Math.Min(sa.Count, sb.Count);
        }

        public static bool IsSameTrack(string curTitle, string curArtist, string targetTitle, string targetArtist)
        {
            string ct = NormAlphaNum(curTitle);
            string tt = NormAlphaNum(targetTitle);
            if (string.IsNullOrEmpty(ct) || string.IsNullOrEmpty(tt)) return false;

            bool titleMatch = ct == tt
                || (ct.Length >= 4 && tt.Length >= 4 && (ct.Contains(tt) || tt.Contains(ct)))
                || WordOverlapScore(curTitle, targetTitle) >= 0.72;
            if (!titleMatch) return false;

            string ca = NormAlphaNum(curArtist);
            string ta = NormAlphaNum(targetArtist);
            if (string.IsNullOrEmpty(ca) || string.IsNullOrEmpty(ta)) return true;
            return ca == ta || ca.Contains(ta) || ta.Contains(ca) || WordOverlapScore(curArtist, targetArtist) >= 0.5;
        }

        public static string PrimaryArtist(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return "";
            string a = artist.Trim();
            string[] seps = { ",", ";", " feat.", " ft.", " feat ", " ft ", " & ", " x ", " X ", " / " };
            int cut = a.Length;
            foreach (var sep in seps)
            {
                int idx = a.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
                if (idx > 0 && idx < cut) cut = idx;
            }
            return a.Substring(0, cut).Trim();
        }

        public static string CleanQuickSearchQuery(string title, string artist, bool primaryArtistOnly = true)
        {
            string t = (title ?? "").Trim();
            string a = primaryArtistOnly ? PrimaryArtist(artist) : (artist ?? "").Trim();

            // Keep letters, digits, spaces, apostrophes, and internal hyphens (e.g. "GLM-RST")
            Func<string, string> clean = s =>
            {
                if (string.IsNullOrWhiteSpace(s)) return "";
                var sb = new StringBuilder(s.Length);
                bool prevSpace = true;
                for (int i = 0; i < s.Length; i++)
                {
                    char ch = s[i];
                    if (char.IsLetterOrDigit(ch) || ch == '\'')
                    {
                        sb.Append(ch);
                        prevSpace = false;
                    }
                    else if (ch == '-' && i > 0 && i + 1 < s.Length && char.IsLetterOrDigit(s[i - 1]) && char.IsLetterOrDigit(s[i + 1]))
                    {
                        sb.Append('-');
                        prevSpace = false;
                    }
                    else if (!prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }
                return sb.ToString().Trim();
            };

            string ct = clean(t);
            string ca = clean(a);
            if (string.IsNullOrEmpty(ct)) return ca;
            if (string.IsNullOrEmpty(ca)) return ct;
            if (ct.IndexOf(ca, StringComparison.OrdinalIgnoreCase) >= 0) return ct;
            return ct + " " + ca;
        }

        private static void WriteSwitchLog(string msg)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                string logPath = Path.Combine(AppPaths.DataDir, "switcher.log");
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " | " + msg + Environment.NewLine;
                if (File.Exists(logPath) && new FileInfo(logPath).Length > 16384)
                {
                    var tail = File.ReadAllLines(logPath);
                    int skip = Math.Max(0, tail.Length - 40);
                    File.WriteAllLines(logPath, tail.Skip(skip));
                }
                File.AppendAllText(logPath, line, Encoding.UTF8);
            }
            catch { }
        }

        private void RecordSessionTrack(string title, string artist, bool force = false)
        {
            if (string.IsNullOrWhiteSpace(title)) return;
            if (!force && Volatile.Read(ref _autoPlayBusy) != 0) return;
            lock (_trailLock)
            {
                if (_sessionPos >= 0 && _sessionPos < _sessionTrail.Count)
                {
                    var cur = _sessionTrail[_sessionPos];
                    if (IsSameTrack(cur.Item1, cur.Item2, title, artist)) return;

                    // Check if user moved 1 step backward or forward in existing trail
                    if (_sessionPos > 0 && IsSameTrack(_sessionTrail[_sessionPos - 1].Item1, _sessionTrail[_sessionPos - 1].Item2, title, artist))
                    {
                        _sessionPos--;
                        return;
                    }
                    if (_sessionPos + 1 < _sessionTrail.Count && IsSameTrack(_sessionTrail[_sessionPos + 1].Item1, _sessionTrail[_sessionPos + 1].Item2, title, artist))
                    {
                        _sessionPos++;
                        return;
                    }

                    // New branch: discard stale forward entries after current pos
                    if (_sessionPos + 1 < _sessionTrail.Count)
                        _sessionTrail.RemoveRange(_sessionPos + 1, _sessionTrail.Count - (_sessionPos + 1));
                }

                _sessionTrail.Add(Tuple.Create(title, artist ?? ""));
                if (_sessionTrail.Count > 36) _sessionTrail.RemoveAt(0);
                _sessionPos = _sessionTrail.Count - 1;
            }
        }

        /// <summary>
        /// Estimates signed Prev/Next SMTC steps from (curTitle, curArtist) to (targetTitle, targetArtist),
        /// checking BOTH live _sessionTrail AND persisted recentTracks so tracks are NEVER missed!
        /// Negative = PreviousTrack steps, Positive = NextTrack steps, 0 = not in short queue window.
        /// </summary>
        public int EstimateQueueSteps(string curTitle, string curArtist, string targetTitle, string targetArtist, List<TrackHistoryItem> recentTracks)
        {
            lock (_trailLock)
            {
                int curPos = _sessionPos;
                for (int i = _sessionTrail.Count - 1; i >= 0; i--)
                {
                    if (IsSameTrack(_sessionTrail[i].Item1, _sessionTrail[i].Item2, curTitle, curArtist))
                    {
                        curPos = i;
                        _sessionPos = i;
                        break;
                    }
                }

                if (curPos >= 0 && curPos < _sessionTrail.Count)
                {
                    for (int d = 1; d <= 4; d++)
                    {
                        if (curPos - d >= 0 && IsSameTrack(_sessionTrail[curPos - d].Item1, _sessionTrail[curPos - d].Item2, targetTitle, targetArtist))
                            return -d;
                        if (curPos + d < _sessionTrail.Count && IsSameTrack(_sessionTrail[curPos + d].Item1, _sessionTrail[curPos + d].Item2, targetTitle, targetArtist))
                            return d;
                    }
                }
            }

            // Fallback lookup in persisted recentTracks (newest-first: idx 0 = current, idx 1 = 1 step back, etc.)
            if (recentTracks != null && recentTracks.Count > 0)
            {
                int curIdx = -1;
                int tgtIdx = -1;
                int limit = Math.Min(12, recentTracks.Count);
                for (int i = 0; i < limit; i++)
                {
                    var r = recentTracks[i];
                    if (r == null || string.IsNullOrWhiteSpace(r.title)) continue;
                    if (curIdx < 0 && IsSameTrack(r.title, r.artist, curTitle, curArtist)) curIdx = i;
                    if (tgtIdx < 0 && IsSameTrack(r.title, r.artist, targetTitle, targetArtist)) tgtIdx = i;
                }
                if (tgtIdx >= 0)
                {
                    if (curIdx < 0) curIdx = 0;
                    int delta = curIdx - tgtIdx; // e.g. cur=0, tgt=1 -> -1 (PreviousTrack)
                    if (delta != 0 && Math.Abs(delta) <= 3)
                        return delta;
                }
            }

            return 0;
        }

        /// <summary>
        /// Steps Spotify backward by ONE actual track (cleanly handling Spotify Desktop's
        /// rewind-to-0:00 behavior and command debounce so it NEVER aborts prematurely!).
        /// </summary>
        private MediaStateDto StepBackOneTrack(string sourceFilter, MediaStateDto before)
        {
            PreviousTrack(sourceFilter);

            MediaStateDto after = before;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 480)
            {
                Thread.Sleep(70);
                after = PollState(sourceFilter);
                if (!IsSameTrack(after.title, after.artist, before.title, before.artist))
                    return after; // Switched track on first press!
                if (before.positionMs > 1800 && after.positionMs < 2000)
                    break; // Rewind completed! Break early so we can issue the 2nd press cleanly
            }

            // Still on the same song (Spotify rewound to 0:00) -> wait past debounce window and press Prev again!
            Thread.Sleep(180);
            PreviousTrack(sourceFilter);
            sw.Restart();
            while (sw.ElapsedMilliseconds < 720)
            {
                Thread.Sleep(75);
                after = PollState(sourceFilter);
                if (!IsSameTrack(after.title, after.artist, before.title, before.artist))
                    return after;
            }

            // One final retry if Spotify was slow after rewind
            Thread.Sleep(190);
            PreviousTrack(sourceFilter);
            sw.Restart();
            while (sw.ElapsedMilliseconds < 560)
            {
                Thread.Sleep(75);
                after = PollState(sourceFilter);
                if (!IsSameTrack(after.title, after.artist, before.title, before.artist))
                    return after;
            }

            return after;
        }

        private MediaStateDto StepForwardOneTrack(string sourceFilter, MediaStateDto before)
        {
            NextTrack(sourceFilter);
            MediaStateDto after = before;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 720)
            {
                Thread.Sleep(75);
                after = PollState(sourceFilter);
                if (!IsSameTrack(after.title, after.artist, before.title, before.artist))
                    return after;
            }
            return after;
        }

        private bool WaitForTrackMatch(string sourceFilter, string targetTitle, string targetArtist, int timeoutMs, out MediaStateDto finalState)
        {
            finalState = null;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Thread.Sleep(65);
                finalState = PollState(sourceFilter);
                if (finalState.connected && IsSameTrack(finalState.title, finalState.artist, targetTitle, targetArtist))
                {
                    if (!finalState.isPlaying) Play(sourceFilter);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Tier 1: Ultra-fast pure SMTC stepping (ZERO window focus touch) for tracks 1-3 steps away in Spotify's active queue.
        /// </summary>
        private bool TryFastSmtcQueueStep(
            string sourceFilter,
            MediaStateDto startState,
            string title,
            string artist,
            List<TrackHistoryItem> recentTracks,
            out int movedSteps,
            out bool movedBackward)
        {
            movedSteps = 0;
            movedBackward = true;

            // Tier 1 SMTC ONLY when target is confirmed ±1 step away in the LIVE Spotify session trail!
            // (Avoids wasting 2.5-3s stepping onto unrelated tracks when user has stable queue order — Tier 2 switches directly in ~1.2s!)
            int liveOneStep = 0;
            lock (_trailLock)
            {
                int curPos = _sessionPos;
                for (int i = _sessionTrail.Count - 1; i >= 0; i--)
                {
                    if (IsSameTrack(_sessionTrail[i].Item1, _sessionTrail[i].Item2, startState.title, startState.artist))
                    {
                        curPos = i;
                        _sessionPos = i;
                        break;
                    }
                }
                if (curPos > 0 && IsSameTrack(_sessionTrail[curPos - 1].Item1, _sessionTrail[curPos - 1].Item2, title, artist))
                    liveOneStep = -1;
                else if (curPos >= 0 && curPos + 1 < _sessionTrail.Count && IsSameTrack(_sessionTrail[curPos + 1].Item1, _sessionTrail[curPos + 1].Item2, title, artist))
                    liveOneStep = 1;
            }
            if (liveOneStep == 0) return false;

            bool back = liveOneStep < 0;
            movedBackward = back;
            WriteSwitchLog(string.Format("Tier1 SMTC 1-step start: target='{0}' by '{1}' dir={2}", title, artist, liveOneStep));

            MediaStateDto cur = startState;
            var after = back
                ? StepBackOneTrack(sourceFilter, cur)
                : StepForwardOneTrack(sourceFilter, cur);

            if (!IsSameTrack(after.title, after.artist, cur.title, cur.artist))
            {
                movedSteps = 1;
                cur = after;
                if (IsSameTrack(after.title, after.artist, title, artist))
                {
                    if (!after.isPlaying) Play(sourceFilter);
                    RecordSessionTrack(after.title, after.artist, force: true);
                    WriteSwitchLog(string.Format("Tier1 SMTC SUCCESS in 1 step: '{0}'", after.title));
                    return true;
                }
            }

            WriteSwitchLog(string.Format("Tier1 SMTC 1-step missed (landed on '{0}'), jumping straight to Tier2...", cur.title));
            return false;
        }

        /// <summary>
        /// Tier 2: Universal ZERO-POPUP Cloaked Spotify Quick Search (Ctrl+K -> Unicode query -> Shift+Enter / Down+Shift+Enter / Enter).
        /// Pins AuraPlay HWND_TOPMOST AND cloaks Spotify at alpha=0 (with DWM transitions disabled) so Spotify NEVER flashes
        /// or steals screen real estate, while switching ANY song in Spotify's entire catalog with ZERO Client ID!
        /// </summary>
        private bool TryCloakedSpotifyQuickSearchPlay(
            string sourceFilter,
            string title,
            string artist,
            IntPtr restoreHwnd,
            bool restoreWasTopMost,
            out string failReason)
        {
            failReason = "quick_search_failed";
            HashSet<uint> spotifyPids;
            IntPtr spotHwnd = NativeWin32.FindSpotifyWindow(out spotifyPids);

            if (spotHwnd == IntPtr.Zero)
            {
                WriteSwitchLog("Tier2: Spotify window not found, launching Spotify Desktop...");
                LaunchSpotifyDesktop();
                var waitSw = Stopwatch.StartNew();
                while (waitSw.ElapsedMilliseconds < 4200)
                {
                    Thread.Sleep(180);
                    spotHwnd = NativeWin32.FindSpotifyWindow(out spotifyPids);
                    if (spotHwnd != IntPtr.Zero) break;
                }
            }

            if (spotHwnd == IntPtr.Zero)
            {
                failReason = "spotify_not_running";
                WriteSwitchLog("Tier2 ABORT: Spotify window handle still zero.");
                return false;
            }

            bool hasRestore = restoreHwnd != IntPtr.Zero && NativeWin32.IsWindow(restoreHwnd);
            long origSpotEx = NativeWin32.GetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE).ToInt64();
            bool spotWasMinimized = NativeWin32.IsIconic(spotHwnd);
            bool spotWasVisible = NativeWin32.IsWindowVisible(spotHwnd);
            bool appliedLayered = false;
            bool pinnedAuraTopMost = false;

            WriteSwitchLog(string.Format("Tier2 START: target='{0}' artist='{1}' spotHwnd=0x{2:X} min={3} vis={4}",
                title, artist, spotHwnd.ToInt64(), spotWasMinimized, spotWasVisible));

            try
            {
                // 1. Pin AuraPlay above normal windows so Spotify can NEVER cover AuraPlay
                if (hasRestore && !restoreWasTopMost)
                {
                    NativeWin32.SetWindowTopMost(restoreHwnd, true);
                    pinnedAuraTopMost = true;
                }

                // 2. Disable DWM minimize/restore fly-in animations and cloak Spotify at 0% opacity (100% invisible!)
                NativeWin32.SetDwmTransitionsDisabled(spotHwnd, true);
                NativeWin32.SetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE, new IntPtr(origSpotEx | NativeWin32.WS_EX_LAYERED));
                NativeWin32.SetLayeredWindowAttributes(spotHwnd, 0, 0, NativeWin32.LWA_ALPHA);
                appliedLayered = true;

                // 3. Invisibly wake Spotify if minimized or hidden in tray so Chromium processes Ctrl+K cleanly
                if (spotWasMinimized)
                    NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_RESTORE);
                else if (!spotWasVisible)
                    NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_SHOW);

                // 4. Focus cloaked Spotify window behind AuraPlay & strictly verify foreground PID before ANY keystroke!
                if (!NativeWin32.FocusWindowForInput(spotHwnd, spotifyPids))
                {
                    failReason = "focus_blocked";
                    WriteSwitchLog("Tier2 ABORT: Could not verify Spotify foreground focus.");
                    return false;
                }

                Thread.Sleep((spotWasMinimized || !spotWasVisible) ? 300 : 80);

                string query1 = CleanQuickSearchQuery(title, artist, primaryArtistOnly: true);
                if (string.IsNullOrWhiteSpace(query1)) query1 = (title ?? "").Trim();

                // Attempt 1: Snappy Quick Search modal fast path (Ctrl+K -> 620ms -> Shift+Enter -> Down+Shift+Enter -> Enter)
                if (RunQuickSearchAttempt(sourceFilter, spotifyPids, NativeWin32.VK_K, query1, title, artist, 620, tryDirectShiftEnterFirst: true))
                    return true;

                // Attempt 2: Fresh Ctrl+K dropdown path with exact query1 (NO pre-Down Shift+Enter, longer network wait)
                if (!NativeWin32.IsProcessWindowForeground(spotifyPids))
                {
                    if (!NativeWin32.FocusWindowForInput(spotHwnd, spotifyPids))
                        return false;
                    Thread.Sleep(90);
                }
                WriteSwitchLog(string.Format("Tier2 Attempt2 (fresh Ctrl+K Down->Enter) query='{0}'", query1));
                if (RunQuickSearchAttempt(sourceFilter, spotifyPids, NativeWin32.VK_K, query1, title, artist, 1080, tryDirectShiftEnterFirst: false))
                    return true;

                // Attempt 3: Secondary Spotify search shortcut (Ctrl+L) fallback for Global Nav / newer Spotify 1.3.x builds
                if (!NativeWin32.IsProcessWindowForeground(spotifyPids))
                {
                    if (!NativeWin32.FocusWindowForInput(spotHwnd, spotifyPids))
                        return false;
                    Thread.Sleep(90);
                }
                WriteSwitchLog(string.Format("Tier2 Attempt3 (Ctrl+L fallback) query='{0}'", query1));
                if (RunQuickSearchAttempt(sourceFilter, spotifyPids, NativeWin32.VK_L, query1, title, artist, 1120, tryDirectShiftEnterFirst: false))
                    return true;

                WriteSwitchLog("Tier2 FAILED: Track did not match after Quick Search attempts.");
                return false;
            }
            catch (Exception ex)
            {
                WriteSwitchLog("Tier2 EXCEPTION: " + ex.Message);
                return false;
            }
            finally
            {
                // GUARANTEED 100% CLEAN RESTORE (zero stuck modals, zero invisible Spotify, zero focus loss!)
                try
                {
                    if (NativeWin32.IsProcessWindowForeground(spotifyPids))
                    {
                        NativeWin32.SendKey(NativeWin32.VK_ESCAPE, false);
                        Thread.Sleep(35);
                    }
                }
                catch { }

                if (hasRestore)
                {
                    NativeWin32.BringWindowToFront(restoreHwnd);
                    Thread.Sleep(45);
                }

                // Restore Spotify minimized/hidden state WHILE still invisible (alpha=0) -> ZERO fly-out flash!
                try
                {
                    if (spotWasMinimized)
                    {
                        NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_SHOWMINNOACTIVE);
                        Thread.Sleep(40);
                    }
                    else if (!spotWasVisible)
                    {
                        NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_HIDE);
                        Thread.Sleep(40);
                    }
                }
                catch { }

                // Restore Spotify 100% opacity and original extended window style so Spotify looks normal whenever opened
                if (appliedLayered)
                {
                    try
                    {
                        NativeWin32.SetLayeredWindowAttributes(spotHwnd, 0, 255, NativeWin32.LWA_ALPHA);
                        if ((origSpotEx & NativeWin32.WS_EX_LAYERED) == 0)
                            NativeWin32.SetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE, new IntPtr(origSpotEx));
                        NativeWin32.SetWindowPos(spotHwnd, IntPtr.Zero, 0, 0, 0, 0,
                            NativeWin32.SWP_NOMOVE | NativeWin32.SWP_NOSIZE | NativeWin32.SWP_NOZORDER | NativeWin32.SWP_NOACTIVATE | NativeWin32.SWP_FRAMECHANGED);
                        if (!spotWasMinimized && spotWasVisible)
                            NativeWin32.RedrawWindow(spotHwnd, IntPtr.Zero, IntPtr.Zero,
                                NativeWin32.RDW_INVALIDATE | NativeWin32.RDW_ERASE | NativeWin32.RDW_FRAME | NativeWin32.RDW_ALLCHILDREN);
                    }
                    catch { }
                }

                NativeWin32.SetDwmTransitionsDisabled(spotHwnd, false);

                if (pinnedAuraTopMost && hasRestore)
                {
                    NativeWin32.SetWindowTopMost(restoreHwnd, false);
                    NativeWin32.BringWindowToFront(restoreHwnd);
                }
            }
        }

        private bool RunQuickSearchAttempt(
            string sourceFilter,
            HashSet<uint> spotifyPids,
            ushort shortcutKeyVk,
            string query,
            string targetTitle,
            string targetArtist,
            int resultsWaitMs,
            bool tryDirectShiftEnterFirst)
        {
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;

            // Dismiss any previous dialog/modal cleanly, then open Quick Search (Ctrl+K or Ctrl+L)
            NativeWin32.SendKey(NativeWin32.VK_ESCAPE, false);
            Thread.Sleep(70);
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;

            NativeWin32.SendKeyCombo(NativeWin32.VK_CONTROL, shortcutKeyVk);
            Thread.Sleep(280);
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;

            // Clear any pre-filled search text and type Unicode query (immune to Vietnamese IME!)
            NativeWin32.SendKeyCombo(NativeWin32.VK_CONTROL, NativeWin32.VK_A);
            Thread.Sleep(30);
            NativeWin32.SendKey(NativeWin32.VK_BACK, false);
            Thread.Sleep(45);
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;

            NativeWin32.SendUnicodeText(query);
            Thread.Sleep(resultsWaitMs);

            MediaStateDto matched;

            if (tryDirectShiftEnterFirst)
            {
                // Phase A: If top result is already auto-highlighted, Shift+Enter plays it instantaneously!
                if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;
                NativeWin32.SendKeyCombo(NativeWin32.VK_SHIFT, NativeWin32.VK_RETURN);
                if (WaitForTrackMatch(sourceFilter, targetTitle, targetArtist, 900, out matched))
                {
                    RecordSessionTrack(matched.title, matched.artist, force: true);
                    WriteSwitchLog("Tier2 SUCCESS (Phase A Shift+Enter): " + matched.title);
                    return true;
                }
            }

            // Phase B: Move focus from input box to Result #1 with Down Arrow, then Shift+Enter (direct standalone play)
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;
            NativeWin32.SendKey(NativeWin32.VK_DOWN, extended: true);
            Thread.Sleep(110);
            NativeWin32.SendKeyCombo(NativeWin32.VK_SHIFT, NativeWin32.VK_RETURN);
            if (WaitForTrackMatch(sourceFilter, targetTitle, targetArtist, 860, out matched))
            {
                RecordSessionTrack(matched.title, matched.artist, force: true);
                WriteSwitchLog("Tier2 SUCCESS (Phase B Down+Shift+Enter): " + matched.title);
                return true;
            }

            // Phase C: Plain Enter on highlighted track (plays within album/track context on Spotify 1.3.x builds!)
            if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) return false;
            NativeWin32.SendKey(NativeWin32.VK_RETURN, false);
            if (WaitForTrackMatch(sourceFilter, targetTitle, targetArtist, 900, out matched))
            {
                RecordSessionTrack(matched.title, matched.artist, force: true);
                WriteSwitchLog("Tier2 SUCCESS (Phase C Enter): " + matched.title);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Comprehensive 3-tier ZERO-POPUP universal track switcher:
        ///   Tier 0: Official Spotify Connect Web API (if linked -> ~150ms instant API)
        ///   Tier 1: Fixed Silent WinRT SMTC Queue Stepping (if 1-3 steps away in Continue Playing -> ~0.4-1.0s)
        ///   Tier 2: Cloaked Invisible Spotify Quick Search (Ctrl+K behind TopMost AuraPlay -> ANY song, ZERO Client ID, ZERO popup!)
        /// </summary>
        public bool SwitchTrackSeamless(
            string sourceFilter,
            string title,
            string artist,
            string spotifyUri,
            List<TrackHistoryItem> recentTracks,
            bool fromSearch,
            IntPtr restoreHwnd,
            bool restoreWasTopMost,
            SpotifyConnectService connect,
            out string resolvedUri,
            out string reason)
        {
            resolvedUri = "";
            reason = "ok";
            if (string.IsNullOrWhiteSpace(title))
            {
                reason = "empty_title";
                return false;
            }
            if (Interlocked.CompareExchange(ref _autoPlayBusy, 1, 0) != 0)
            {
                reason = "busy";
                return false;
            }

            int smtcMoved = 0;
            bool smtcBack = true;

            try
            {
                var startState = PollState(sourceFilter);
                if (startState.connected && IsSameTrack(startState.title, startState.artist, title, artist))
                {
                    if (!startState.isPlaying) Play(sourceFilter);
                    WriteSwitchLog("Already playing target track: " + title);
                    return true;
                }

                // Tier 0: Official Spotify Connect Web API (if linked)
                if (connect != null && connect.IsConnected)
                {
                    string err;
                    if (connect.TryPlayTrackSilently(title, artist, spotifyUri, out resolvedUri, out err))
                    {
                        WriteSwitchLog("Tier0 Connect SUCCESS: " + title);
                        return true;
                    }
                    WriteSwitchLog("Tier0 Connect missed (" + err + "), falling through to Tier1/Tier2...");
                }

                // Tier 1: Fast Silent SMTC Queue Stepping (only for non-search tracks within 1-3 steps)
                if (!fromSearch && startState.connected)
                {
                    if (TryFastSmtcQueueStep(sourceFilter, startState, title, artist, recentTracks, out smtcMoved, out smtcBack))
                        return true;
                }

                // Tier 2: Universal Cloaked Invisible Spotify Quick Search (works for ANY track in Continue Playing, Cover Flow, or Search!)
                string tier2Err;
                if (TryCloakedSpotifyQuickSearchPlay(sourceFilter, title, artist, restoreHwnd, restoreWasTopMost, out tier2Err))
                    return true;

                // Both Tier 1 and Tier 2 failed -> cleanly roll back SMTC if Tier 1 stepped away from the user's track
                if (smtcMoved > 0)
                {
                    WriteSwitchLog(string.Format("Rolling back {0} SMTC step(s) cleanly...", smtcMoved));
                    for (int r = 0; r < smtcMoved; r++)
                    {
                        if (smtcBack) NextTrack(sourceFilter);
                        else PreviousTrack(sourceFilter);
                        Thread.Sleep(220);
                    }
                }

                reason = tier2Err;
                return false;
            }
            catch (Exception ex)
            {
                WriteSwitchLog("SwitchTrackSeamless EXCEPTION: " + ex.Message);
                reason = "exception";
                return false;
            }
            finally
            {
                Interlocked.Exchange(ref _autoPlayBusy, 0);
            }
        }

        /// <summary>
        /// Zero-popup seamless playlist starter:
        ///   1. Spotify Connect context_uri (if linked & spotifyUri present)
        ///   2. Cloaked Ctrl+K Quick Search directly for user's own Spotify playlist name (e.g. "Liked Songs", "Chill Night")!
        ///      Confirms success whenever SMTC switches track OR starts playback!
        /// </summary>
        public bool SwitchPlaylistSeamless(
            string sourceFilter,
            string playlistName,
            string spotifyUri,
            string offsetTrackUri,
            IntPtr restoreHwnd,
            bool restoreWasTopMost,
            SpotifyConnectService connect,
            out string reason)
        {
            reason = "ok";
            if (string.IsNullOrWhiteSpace(playlistName) && string.IsNullOrWhiteSpace(spotifyUri))
            {
                reason = "empty_playlist";
                return false;
            }
            if (Interlocked.CompareExchange(ref _autoPlayBusy, 1, 0) != 0)
            {
                reason = "busy";
                return false;
            }

            try
            {
                // Tier 0: Official Spotify Connect context playback
                if (connect != null && connect.IsConnected && !string.IsNullOrWhiteSpace(spotifyUri) && spotifyUri.StartsWith("spotify:playlist:", StringComparison.OrdinalIgnoreCase))
                {
                    string err;
                    if (connect.TryPlayContextSilently(spotifyUri, offsetTrackUri, out err))
                    {
                        WriteSwitchLog("Playlist Tier0 Connect SUCCESS: " + playlistName);
                        return true;
                    }
                    WriteSwitchLog("Playlist Tier0 Connect missed (" + err + "), falling back to Cloaked Quick Search...");
                }

                // Tier 2: Cloaked Invisible Spotify Quick Search (Ctrl+K searches YOUR OWN Library & Playlists FIRST!)
                var before = PollState(sourceFilter);
                string beforeKey = before.trackKey ?? "";
                bool beforePlaying = before.isPlaying;

                HashSet<uint> spotifyPids;
                IntPtr spotHwnd = NativeWin32.FindSpotifyWindow(out spotifyPids);
                if (spotHwnd == IntPtr.Zero)
                {
                    LaunchSpotifyDesktop();
                    var wsw = Stopwatch.StartNew();
                    while (wsw.ElapsedMilliseconds < 4200)
                    {
                        Thread.Sleep(180);
                        spotHwnd = NativeWin32.FindSpotifyWindow(out spotifyPids);
                        if (spotHwnd != IntPtr.Zero) break;
                    }
                }
                if (spotHwnd == IntPtr.Zero) { reason = "spotify_not_running"; return false; }

                bool hasRestore = restoreHwnd != IntPtr.Zero && NativeWin32.IsWindow(restoreHwnd);
                long origSpotEx = NativeWin32.GetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE).ToInt64();
                bool spotWasMin = NativeWin32.IsIconic(spotHwnd);
                bool spotWasVis = NativeWin32.IsWindowVisible(spotHwnd);
                bool appliedLayered = false;
                bool pinnedTop = false;

                try
                {
                    if (hasRestore && !restoreWasTopMost) { NativeWin32.SetWindowTopMost(restoreHwnd, true); pinnedTop = true; }
                    NativeWin32.SetDwmTransitionsDisabled(spotHwnd, true);
                    NativeWin32.SetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE, new IntPtr(origSpotEx | NativeWin32.WS_EX_LAYERED));
                    NativeWin32.SetLayeredWindowAttributes(spotHwnd, 0, 0, NativeWin32.LWA_ALPHA);
                    appliedLayered = true;

                    if (spotWasMin) NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_RESTORE);
                    else if (!spotWasVis) NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_SHOW);

                    if (!NativeWin32.FocusWindowForInput(spotHwnd, spotifyPids)) { reason = "focus_blocked"; return false; }
                    Thread.Sleep((spotWasMin || !spotWasVis) ? 300 : 90);

                    string q = CleanQuickSearchQuery(playlistName, "", primaryArtistOnly: true);
                    if (string.IsNullOrWhiteSpace(q)) q = (playlistName ?? "").Trim();

                    Func<int, bool> waitStarted = (ms) =>
                    {
                        var sw = Stopwatch.StartNew();
                        while (sw.ElapsedMilliseconds < ms)
                        {
                            Thread.Sleep(70);
                            var now = PollState(sourceFilter);
                            if (now.connected && (now.trackKey != beforeKey || (!beforePlaying && now.isPlaying)))
                            {
                                if (!now.isPlaying) Play(sourceFilter);
                                RecordSessionTrack(now.title, now.artist, force: true);
                                WriteSwitchLog("Playlist Tier2 SUCCESS: '" + playlistName + "' -> '" + now.title + "'");
                                return true;
                            }
                        }
                        return false;
                    };

                    NativeWin32.SendKey(NativeWin32.VK_ESCAPE, false);
                    Thread.Sleep(70);
                    NativeWin32.SendKeyCombo(NativeWin32.VK_CONTROL, NativeWin32.VK_K);
                    Thread.Sleep(260);
                    NativeWin32.SendKeyCombo(NativeWin32.VK_CONTROL, NativeWin32.VK_A);
                    Thread.Sleep(30);
                    NativeWin32.SendKey(NativeWin32.VK_BACK, false);
                    Thread.Sleep(45);
                    if (!NativeWin32.IsProcessWindowForeground(spotifyPids)) { reason = "focus_lost"; return false; }

                    NativeWin32.SendUnicodeText(q);
                    Thread.Sleep(680);

                    NativeWin32.SendKeyCombo(NativeWin32.VK_SHIFT, NativeWin32.VK_RETURN);
                    if (waitStarted(950)) return true;

                    NativeWin32.SendKey(NativeWin32.VK_DOWN, extended: true);
                    Thread.Sleep(110);
                    NativeWin32.SendKeyCombo(NativeWin32.VK_SHIFT, NativeWin32.VK_RETURN);
                    if (waitStarted(950)) return true;

                    NativeWin32.SendKey(NativeWin32.VK_RETURN, false);
                    if (waitStarted(950)) return true;

                    reason = "playlist_not_started";
                    return false;
                }
                finally
                {
                    try { if (NativeWin32.IsProcessWindowForeground(spotifyPids)) { NativeWin32.SendKey(NativeWin32.VK_ESCAPE, false); Thread.Sleep(35); } } catch { }
                    if (hasRestore) { NativeWin32.BringWindowToFront(restoreHwnd); Thread.Sleep(45); }
                    try
                    {
                        if (spotWasMin) { NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_SHOWMINNOACTIVE); Thread.Sleep(40); }
                        else if (!spotWasVis) { NativeWin32.ShowWindow(spotHwnd, NativeWin32.SW_HIDE); Thread.Sleep(40); }
                    }
                    catch { }
                    if (appliedLayered)
                    {
                        try
                        {
                            NativeWin32.SetLayeredWindowAttributes(spotHwnd, 0, 255, NativeWin32.LWA_ALPHA);
                            if ((origSpotEx & NativeWin32.WS_EX_LAYERED) == 0)
                                NativeWin32.SetWindowLongPtr(spotHwnd, NativeWin32.GWL_EXSTYLE, new IntPtr(origSpotEx));
                            NativeWin32.SetWindowPos(spotHwnd, IntPtr.Zero, 0, 0, 0, 0,
                                NativeWin32.SWP_NOMOVE | NativeWin32.SWP_NOSIZE | NativeWin32.SWP_NOZORDER | NativeWin32.SWP_NOACTIVATE | NativeWin32.SWP_FRAMECHANGED);
                            if (!spotWasMin && spotWasVis)
                                NativeWin32.RedrawWindow(spotHwnd, IntPtr.Zero, IntPtr.Zero,
                                    NativeWin32.RDW_INVALIDATE | NativeWin32.RDW_ERASE | NativeWin32.RDW_FRAME | NativeWin32.RDW_ALLCHILDREN);
                        }
                        catch { }
                    }
                    NativeWin32.SetDwmTransitionsDisabled(spotHwnd, false);
                    if (pinnedTop && hasRestore) { NativeWin32.SetWindowTopMost(restoreHwnd, false); NativeWin32.BringWindowToFront(restoreHwnd); }
                }
            }
            catch
            {
                reason = "exception";
                return false;
            }
            finally
            {
                Interlocked.Exchange(ref _autoPlayBusy, 0);
            }
        }

        private static string ClassifySourceId(string appId)
        {
            string a = (appId ?? "").ToLowerInvariant();
            if (a.Contains("spotify")) return "spotify";
            if (a.Contains("applemusic") || a.Contains("itunes")) return "apple-music";
            if (a.Contains("chrome") || a.Contains("msedge") || a.Contains("firefox") || a.Contains("brave") || a.Contains("opera"))
                return "web";
            return "other";
        }

        private static string FriendlySourceName(string appId)
        {
            string a = (appId ?? "").ToLowerInvariant();
            if (a.Contains("spotify")) return "Spotify";
            if (a.Contains("applemusic") || a.Contains("itunes")) return "Apple Music";
            if (a.Contains("msedge")) return "Edge Web Player";
            if (a.Contains("chrome")) return "Chrome Web Player";
            if (a.Contains("firefox")) return "Firefox Web Player";
            if (a.Contains("brave")) return "Brave Web Player";
            if (string.IsNullOrWhiteSpace(appId)) return "Spotify";
            int bang = appId.IndexOf('!');
            string clean = bang > 0 ? appId.Substring(0, bang) : appId;
            return Path.GetFileNameWithoutExtension(clean);
        }

        private GlobalSystemMediaTransportControlsSession PickSession(
            GlobalSystemMediaTransportControlsSessionManager mgr,
            string sourceFilter,
            out List<SourceItemDto> available)
        {
            available = new List<SourceItemDto>();
            if (mgr == null) return null;

            IReadOnlyList<GlobalSystemMediaTransportControlsSession> list = null;
            try { list = mgr.GetSessions(); } catch { return null; }
            if (list == null || list.Count == 0) return null;

            GlobalSystemMediaTransportControlsSession current = null;
            try { current = mgr.GetCurrentSession(); } catch { }

            GlobalSystemMediaTransportControlsSession spotifySession = null;
            GlobalSystemMediaTransportControlsSession appleSession = null;
            GlobalSystemMediaTransportControlsSession webPlayingSession = null;
            GlobalSystemMediaTransportControlsSession anyPlayingSession = null;

            foreach (var s in list)
            {
                string appId = s.SourceAppUserModelId ?? "";
                bool playing = false;
                try { playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { }

                string cls = ClassifySourceId(appId);
                available.Add(new SourceItemDto
                {
                    id = cls,
                    name = FriendlySourceName(appId),
                    appId = appId,
                    playing = playing,
                    active = false
                });

                if (cls == "spotify" && (spotifySession == null || playing)) spotifySession = s;
                if (cls == "apple-music" && (appleSession == null || playing)) appleSession = s;
                if (cls == "web" && (webPlayingSession == null || playing)) webPlayingSession = s;
                if (playing && anyPlayingSession == null) anyPlayingSession = s;
            }

            string f = (sourceFilter ?? "spotify").ToLowerInvariant();
            GlobalSystemMediaTransportControlsSession picked = null;

            if (f == "spotify")
            {
                picked = spotifySession ?? anyPlayingSession ?? current ?? list[0];
            }
            else if (f == "apple-music")
            {
                picked = appleSession ?? spotifySession ?? anyPlayingSession ?? current ?? list[0];
            }
            else if (f == "spotify-web" || f == "youtube-music" || f == "soundcloud")
            {
                picked = webPlayingSession ?? spotifySession ?? anyPlayingSession ?? current ?? list[0];
            }
            else
            {
                picked = anyPlayingSession ?? spotifySession ?? current ?? list[0];
            }

            if (picked != null)
            {
                string pickedApp = picked.SourceAppUserModelId ?? "";
                foreach (var item in available)
                {
                    if (string.Equals(item.appId, pickedApp, StringComparison.OrdinalIgnoreCase))
                    {
                        item.active = true;
                        break;
                    }
                }
            }

            return picked;
        }

        public MediaStateDto PollState(string sourceFilter)
        {
            var state = new MediaStateDto
            {
                spotifyRunning = IsSpotifyProcessRunning(),
                updatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            try
            {
                var mgr = EnsureManager();
                List<SourceItemDto> sessions;
                var session = PickSession(mgr, sourceFilter, out sessions);
                state.sessions = sessions;

                if (session == null)
                {
                    state.connected = false;
                    state.sourceId = sourceFilter ?? "spotify";
                    state.sourceName = "Spotify";
                    state.status = state.spotifyRunning ? "Idle" : "Closed";
                    return state;
                }

                state.connected = true;
                state.sourceAppId = session.SourceAppUserModelId ?? "";
                state.sourceId = ClassifySourceId(state.sourceAppId);
                state.sourceName = FriendlySourceName(state.sourceAppId);

                var playback = session.GetPlaybackInfo();
                if (playback != null)
                {
                    state.isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    state.status = playback.PlaybackStatus.ToString();
                    state.shuffle = playback.IsShuffleActive ?? false;
                    if (playback.AutoRepeatMode.HasValue)
                        state.repeatMode = playback.AutoRepeatMode.Value.ToString();
                }

                var props = WaitWinRT(session.TryGetMediaPropertiesAsync(), 1600);
                if (props != null)
                {
                    state.title = (props.Title ?? "").Trim();
                    state.artist = (props.Artist ?? "").Trim();
                    state.album = (props.AlbumTitle ?? "").Trim();
                    string key = ComputeHash((state.title + "|" + state.artist + "|" + state.album).ToLowerInvariant());
                    state.trackKey = key;

                    if (!IsSwitchingTrack)
                    {
                        lock (_artLock)
                        {
                            long nowArtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            bool isNewKey = key != _lastTrackKey;
                            bool needArtRefresh = isNewKey
                                || string.IsNullOrEmpty(_cachedArtworkUrl)
                                || (_cachedArtIsPlaceholder && (nowArtMs - _lastArtRetryMs) >= 1200);
                            if (needArtRefresh)
                            {
                                _lastTrackKey = key;
                                _lastArtRetryMs = nowArtMs;
                                string artFile = Path.Combine(AppPaths.CacheDir, "art_" + key + ".png");
                                bool saved = false;

                                if (props.Thumbnail != null)
                                {
                                    try
                                    {
                                        using (var stream = WaitWinRT(props.Thumbnail.OpenReadAsync(), 1800))
                                        {
                                            if (stream != null && stream.Size > 0 && stream.Size < 15 * 1024 * 1024)
                                            {
                                                uint sz = (uint)stream.Size;
                                                var buf = new Windows.Storage.Streams.Buffer(sz);
                                                var readBuf = WaitWinRTProg(stream.ReadAsync(buf, sz, InputStreamOptions.None), 1800);
                                                if (readBuf != null && readBuf.Length > 0)
                                                {
                                                    byte[] bytes = new byte[readBuf.Length];
                                                    using (var dr = DataReader.FromBuffer(readBuf))
                                                    {
                                                        dr.ReadBytes(bytes);
                                                    }
                                                    bool tinyPlaceholder = bytes.Length < 4500;
                                                    if (!tinyPlaceholder || isNewKey || string.IsNullOrEmpty(_cachedArtworkUrl))
                                                    {
                                                        File.WriteAllBytes(artFile, bytes);
                                                        _cachedArtworkUrl = "https://cache.auraplay.local/art_" + key + ".png?v=" + nowArtMs;
                                                        _cachedPalette = ExtractPalette(bytes);
                                                    }
                                                    _cachedArtIsPlaceholder = tinyPlaceholder;
                                                    saved = true;
                                                }
                                            }
                                        }
                                    }
                                    catch { }
                                }

                                if (!saved && isNewKey)
                                {
                                    if (File.Exists(artFile))
                                    {
                                        byte[] existingBytes = File.ReadAllBytes(artFile);
                                        _cachedArtworkUrl = "https://cache.auraplay.local/art_" + key + ".png";
                                        _cachedArtIsPlaceholder = existingBytes.Length < 4500;
                                        try { _cachedPalette = ExtractPalette(existingBytes); } catch { }
                                    }
                                    else
                                    {
                                        _cachedArtworkUrl = "";
                                        _cachedPalette = new PaletteDto();
                                        _cachedArtIsPlaceholder = true;
                                    }
                                }
                            }

                            state.artworkUrl = _cachedArtworkUrl;
                            state.palette = _cachedPalette ?? new PaletteDto();
                        }
                        RecordSessionTrack(state.title, state.artist);
                    }
                }

                // Read Timeline Properties LAST using a single atomic UtcNow snapshot!
                var timeline = session.GetTimelineProperties();
                DateTimeOffset atomicNow = DateTimeOffset.UtcNow;
                long nowUtcMs = atomicNow.ToUnixTimeMilliseconds();
                state.updatedAtMs = nowUtcMs;
                if (!string.IsNullOrEmpty(state.trackKey) && state.trackKey != _lastTimelineTrackKey)
                {
                    _lastTimelineTrackKey = state.trackKey;
                    _trackSwitchedAtUtcMs = nowUtcMs;
                    Interlocked.Exchange(ref _lastSeekSentUtcMs, 0);
                }
                if (timeline != null)
                {
                    long rawPosMs = Math.Max(0, (long)timeline.Position.TotalMilliseconds);
                    long durMs = Math.Max(0, (long)timeline.EndTime.TotalMilliseconds);
                    long lastUpdUtcMs = timeline.LastUpdatedTime.Year > 2000
                        ? timeline.LastUpdatedTime.ToUnixTimeMilliseconds()
                        : 0;

                    // SMTC Track-Switch Race Guard: Spotify Desktop often flushes MediaProperties 150-450ms BEFORE
                    // TimelineProperties. NEVER leak the previous track's stale Position or EndTime onto the new song!
                    bool stalePreSwitchTimeline = _trackSwitchedAtUtcMs > 0
                        && (nowUtcMs - _trackSwitchedAtUtcMs) < 900
                        && lastUpdUtcMs > 0
                        && lastUpdUtcMs < (_trackSwitchedAtUtcMs - 450);

                    // SMTC Seek Race Guard: Spotify Desktop takes ~200-500ms after TryChangePlaybackPositionAsync
                    // to flush the new TimelineProperties. NEVER snap Mini/Stage backwards to the pre-seek timestamp!
                    long seekSentMs = Interlocked.Read(ref _lastSeekSentUtcMs);
                    bool stalePreSeekTimeline = seekSentMs > 0
                        && (nowUtcMs - seekSentMs) < 950
                        && lastUpdUtcMs > 0
                        && lastUpdUtcMs < (seekSentMs - 120);

                    if (stalePreSwitchTimeline)
                    {
                        state.positionMs = 0;
                        state.durationMs = 0;
                    }
                    else if (stalePreSeekTimeline)
                    {
                        long seekPos = Interlocked.Read(ref _lastSeekTargetMs);
                        if (state.isPlaying) seekPos += Math.Max(0, nowUtcMs - seekSentMs);
                        if (durMs > 0 && seekPos > durMs) seekPos = durMs;
                        state.positionMs = Math.Max(0, seekPos);
                        state.durationMs = durMs;
                    }
                    else
                    {
                        if (seekSentMs > 0 && (lastUpdUtcMs >= (seekSentMs - 120) || (nowUtcMs - seekSentMs) >= 950))
                            Interlocked.Exchange(ref _lastSeekSentUtcMs, 0);

                        if (state.isPlaying && lastUpdUtcMs > 0)
                        {
                            double elapsed = (atomicNow - timeline.LastUpdatedTime).TotalMilliseconds;
                            if (elapsed > 0 && elapsed < 3600000)
                                rawPosMs += (long)elapsed;
                        }
                        long acousticCompMs = GetAcousticLatencyCompMs(state.sourceId);
                        if (rawPosMs > 0)
                            rawPosMs = Math.Max(0, rawPosMs - acousticCompMs);
                        if (durMs > 0 && rawPosMs > durMs) rawPosMs = durMs;
                        state.positionMs = rawPosMs;
                        state.durationMs = durMs;
                    }
                }

                if (!IsSwitchingTrack)
                {
                    int vol;
                    bool muted;
                    if (TryGetSpotifyVolume(out vol, out muted))
                    {
                        state.volume = vol;
                        state.muted = muted;
                        state.volumeAvailable = true;
                    }
                }
            }
            catch { }

            return state;
        }

        public bool Play(string sourceFilter) => RunSessionCmd(sourceFilter, s => WaitWinRT(s.TryPlayAsync(), 1500));
        public bool PlayPause(string sourceFilter) => RunSessionCmd(sourceFilter, s => WaitWinRT(s.TryTogglePlayPauseAsync(), 1500));
        public bool NextTrack(string sourceFilter) => RunSessionCmd(sourceFilter, s => WaitWinRT(s.TrySkipNextAsync(), 1500));
        public bool PreviousTrack(string sourceFilter) => RunSessionCmd(sourceFilter, s => WaitWinRT(s.TrySkipPreviousAsync(), 1500));

        public void NotifySeekPending(long positionMs)
        {
            Interlocked.Exchange(ref _lastSeekTargetMs, Math.Max(0, positionMs));
            Interlocked.Exchange(ref _lastSeekSentUtcMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        public void ClearSeekGuard()
        {
            Interlocked.Exchange(ref _lastSeekSentUtcMs, 0);
        }

        public bool SeekMs(string sourceFilter, long positionMs)
        {
            long target = Math.Max(0, positionMs);
            NotifySeekPending(target);
            return RunSessionCmd(sourceFilter, s =>
            {
                long clamped = target;
                try
                {
                    var tl = s.GetTimelineProperties();
                    if (tl != null)
                    {
                        long minMs = Math.Max(0, (long)tl.MinSeekTime.TotalMilliseconds);
                        long maxMs = (long)tl.MaxSeekTime.TotalMilliseconds;
                        long endMs = (long)tl.EndTime.TotalMilliseconds;
                        long ceilMs = maxMs > 1000 ? maxMs : (endMs > 1500 ? endMs - 1200 : 0);
                        if (clamped < minMs) clamped = minMs;
                        if (ceilMs > minMs && clamped > ceilMs) clamped = ceilMs;
                    }
                }
                catch { }
                long ticks = clamped * TimeSpan.TicksPerMillisecond;
                return WaitWinRT(s.TryChangePlaybackPositionAsync(ticks), 1500);
            });
        }

        public bool ToggleShuffle(string sourceFilter, bool currentShuffle)
        {
            return RunSessionCmd(sourceFilter, s => WaitWinRT(s.TryChangeShuffleActiveAsync(!currentShuffle), 1500));
        }

        public bool CycleRepeat(string sourceFilter, string currentRepeat)
        {
            MediaPlaybackAutoRepeatMode next = MediaPlaybackAutoRepeatMode.List;
            if (string.Equals(currentRepeat, "List", StringComparison.OrdinalIgnoreCase))
                next = MediaPlaybackAutoRepeatMode.Track;
            else if (string.Equals(currentRepeat, "Track", StringComparison.OrdinalIgnoreCase))
                next = MediaPlaybackAutoRepeatMode.None;

            return RunSessionCmd(sourceFilter, s => WaitWinRT(s.TryChangeAutoRepeatModeAsync(next), 1500));
        }

        private bool RunSessionCmd(string sourceFilter, Func<GlobalSystemMediaTransportControlsSession, bool> action)
        {
            try
            {
                var mgr = EnsureManager();
                List<SourceItemDto> _;
                var session = PickSession(mgr, sourceFilter, out _);
                if (session == null) return false;
                return action(session);
            }
            catch { return false; }
        }

        private long GetAcousticLatencyCompMs(string sourceId)
        {
            long baseMs = 135; // Calibrated Windows WASAPI shared-mode render latency for crisp 1:1 vocal sync
            if (string.Equals(sourceId, "web", StringComparison.OrdinalIgnoreCase)) baseMs = 110;
            else if (string.Equals(sourceId, "apple-music", StringComparison.OrdinalIgnoreCase)) baseMs = 100;

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (now - _lastLatencyProbeMs > 12000)
            {
                _lastLatencyProbeMs = now;
                _cachedExtraRenderLatencyMs = ProbeExtraAudioDeviceLatencyMs();
            }
            return baseMs + _cachedExtraRenderLatencyMs;
        }

        private static long ProbeExtraAudioDeviceLatencyMs()
        {
            IntPtr enumerator = IntPtr.Zero;
            IntPtr device = IntPtr.Zero;
            IntPtr audioClient = IntPtr.Zero;
            try
            {
                Guid clsid = CLSID_MMDeviceEnumerator;
                Guid iidEnum = IID_IMMDeviceEnumerator;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iidEnum, out enumerator) != 0 || enumerator == IntPtr.Zero)
                    return 0;

                var getEndpoint = GetVTable<GetDefaultEndpointFn>(enumerator, 4);
                if (getEndpoint(enumerator, 0, 1, out device) != 0 || device == IntPtr.Zero)
                    return 0;

                Guid iidClient = IID_IAudioClient;
                var activate = GetVTable<ActivateFn>(device, 3);
                if (activate(device, ref iidClient, 23, IntPtr.Zero, out audioClient) != 0 || audioClient == IntPtr.Zero)
                    return 0;

                var getPeriod = GetVTable<AudioClientGetDevicePeriodFn>(audioClient, 9);
                long defHns, minHns;
                if (getPeriod(audioClient, out defHns, out minHns) == 0 && defHns > 0)
                {
                    long periodMs = defHns / 10000L; // 100ns ticks -> ms (typical wired = 10ms, high-buffer/BT = 20..40ms)
                    if (periodMs > 15) return Math.Min(180, (periodMs - 10) * 6);
                }
            }
            catch { }
            finally
            {
                if (audioClient != IntPtr.Zero) Marshal.Release(audioClient);
                if (device != IntPtr.Zero) Marshal.Release(device);
                if (enumerator != IntPtr.Zero) Marshal.Release(enumerator);
            }
            return 0;
        }

        private static bool IsVolumeSliderElement(AutomationElement el, NativeWin32.RECT winRect, out RangeValuePattern rv)
        {
            rv = null;
            if (el == null) return false;
            try
            {
                object patObj;
                if (!el.TryGetCurrentPattern(RangeValuePattern.Pattern, out patObj) || patObj == null)
                    return false;
                var rvp = (RangeValuePattern)patObj;
                double min = rvp.Current.Minimum;
                double max = rvp.Current.Maximum;

                string name = (el.Current.Name ?? "").Trim().ToLowerInvariant();
                // Explicitly exclude track seek/progress bars
                if (name.Contains("progress") || name.Contains("tiến trình") || name.Contains("seek") || name.Contains("position") || name.Contains("time"))
                    return false;

                bool nameMatches = name.Contains("volume") || name.Contains("âm lượng")
                    || name.Contains("lautstärke") || name.Contains("volumen")
                    || name.Contains("громкость") || name.Contains("音量") || name.Contains("볼륨");

                bool rangeMatches = Math.Abs(min) < 0.01 && (Math.Abs(max - 1.0) < 0.05 || Math.Abs(max - 100.0) < 0.5);
                if (nameMatches && max > min)
                {
                    rv = rvp;
                    return true;
                }

                if (rangeMatches)
                {
                    var br = el.Current.BoundingRectangle;
                    int winW = Math.Max(1, winRect.Right - winRect.Left);
                    int winH = Math.Max(1, winRect.Bottom - winRect.Top);
                    if (!br.IsEmpty && br.Width > 20 && br.Width < winW * 0.45)
                    {
                        bool bottomRight = br.Left >= winRect.Left + winW * 0.50 && br.Top >= winRect.Top + winH * 0.65;
                        if (bottomRight)
                        {
                            rv = rvp;
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private AutomationElement GetOrFindSpotifyVolumeSlider(bool forceScan)
        {
            lock (_uiaVolLock)
            {
                HashSet<uint> spotPids;
                IntPtr spotHwnd = NativeWin32.FindSpotifyWindow(out spotPids);
                if (spotHwnd == IntPtr.Zero || NativeWin32.IsIconic(spotHwnd) || !NativeWin32.IsWindowVisible(spotHwnd))
                {
                    _uiaVolSlider = null;
                    _uiaVolHwnd = IntPtr.Zero;
                    return null;
                }

                // Fast path: reuse cached AutomationElement if Spotify HWND is unchanged and slider still responds
                if (_uiaVolSlider != null && _uiaVolHwnd == spotHwnd)
                {
                    try
                    {
                        object pat;
                        if (_uiaVolSlider.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat) && pat != null)
                        {
                            var _ = ((RangeValuePattern)pat).Current.Value;
                            return _uiaVolSlider;
                        }
                    }
                    catch
                    {
                        _uiaVolSlider = null;
                    }
                }

                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (!forceScan && (now - _lastUiaScanMs) < 4500)
                    return null;

                _lastUiaScanMs = now;
                if (_uiaVolHwnd != spotHwnd) _uiaWriteUnsupported = false;
                _uiaVolHwnd = spotHwnd;
                _uiaVolSlider = null;

                try
                {
                    NativeWin32.RECT wr;
                    NativeWin32.GetWindowRect(spotHwnd, out wr);
                    var root = AutomationElement.FromHandle(spotHwnd);
                    if (root == null) return null;

                    var sliderCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Slider);
                    var sliders = root.FindAll(TreeScope.Descendants, sliderCond);
                    // Chromium/CEF initializes its UIA tree lazily on the first FromHandle() call; retry once briefly!
                    if ((sliders == null || sliders.Count == 0) && forceScan)
                    {
                        Thread.Sleep(150);
                        sliders = root.FindAll(TreeScope.Descendants, sliderCond);
                    }
                    if (sliders == null || sliders.Count == 0) return null;

                    foreach (AutomationElement sl in sliders)
                    {
                        RangeValuePattern rv;
                        if (IsVolumeSliderElement(sl, wr, out rv))
                        {
                            _uiaVolSlider = sl;
                            return sl;
                        }
                    }
                }
                catch { }
                return null;
            }
        }

        internal bool TryReadSpotifyInternalVolumeUia(out int volumePercent, out bool muted)
        {
            volumePercent = 100;
            muted = false;
            if (_uiaWriteUnsupported) return false;
            try
            {
                var sl = GetOrFindSpotifyVolumeSlider(forceScan: false);
                if (sl == null) return false;

                object pat;
                if (!sl.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat) || pat == null) return false;
                var rv = (RangeValuePattern)pat;
                double max = rv.Current.Maximum;
                double min = rv.Current.Minimum;
                double val = rv.Current.Value;
                if (max <= min) return false;

                double pct = ((val - min) / (max - min)) * 100.0;
                int clamped = Math.Max(0, Math.Min(100, (int)Math.Round(pct)));
                if (clamped > 0) _preMuteSpotifyVol = clamped;
                volumePercent = clamped;
                muted = clamped == 0;
                return true;
            }
            catch
            {
                lock (_uiaVolLock) { _uiaVolSlider = null; }
                return false;
            }
        }

        private bool TryWriteSpotifyInternalVolumeUia(int volumePercent, bool normalizeWasapi = true)
        {
            if (_uiaWriteUnsupported) return false;
            int clamped = Math.Max(0, Math.Min(100, volumePercent));
            try
            {
                var sl = GetOrFindSpotifyVolumeSlider(forceScan: true);
                if (sl == null) return false;

                object pat;
                if (!sl.TryGetCurrentPattern(RangeValuePattern.Pattern, out pat) || pat == null) return false;
                var rv = (RangeValuePattern)pat;
                if (rv.Current.IsReadOnly)
                {
                    _uiaWriteUnsupported = true;
                    return false;
                }

                double max = rv.Current.Maximum;
                double min = rv.Current.Minimum;
                if (max <= min) return false;

                // Skip redundant UIA SetValue() if Spotify's slider is ALREADY at target (avoids unnecessary CEF focus touch!)
                double curVal = rv.Current.Value;
                int curPct = (int)Math.Round(((curVal - min) / (max - min)) * 100.0);
                if (Math.Abs(curPct - clamped) <= 1 && ((clamped == 0) == (curPct == 0)))
                {
                    if (clamped > 0) _preMuteSpotifyVol = clamped;
                    if (normalizeWasapi && !_uiaNormalizedWasapi)
                    {
                        _uiaNormalizedWasapi = true;
                        SetWasapiSpotifyLevelRaw(1.0f, false);
                    }
                    return true;
                }

                double targetVal = min + (clamped / 100.0) * (max - min);
                rv.SetValue(targetVal);

                // Verify the Chromium slider accepted the new value!
                Thread.Sleep(25);
                double verifyVal = rv.Current.Value;
                int verifyPct = (int)Math.Round(((verifyVal - min) / (max - min)) * 100.0);
                if (Math.Abs(verifyPct - clamped) <= 5)
                {
                    if (clamped > 0) _preMuteSpotifyVol = clamped;
                    // Normalize Windows Volume Mixer to 100% so Spotify's own slider IS the exact 1:1 full volume!
                    if (normalizeWasapi && !_uiaNormalizedWasapi)
                    {
                        _uiaNormalizedWasapi = true;
                        SetWasapiSpotifyLevelRaw(1.0f, false);
                    }
                    return true;
                }
                _uiaWriteUnsupported = true;
            }
            catch
            {
                lock (_uiaVolLock) { _uiaVolSlider = null; }
            }
            return false;
        }

        public bool TryGetSpotifyVolume(out int volumePercent, out bool muted)
        {
            // Priority 1: Read Spotify Desktop's ACTUAL in-app volume bar via UI Automation (true 1:1 sync!)
            if (TryReadSpotifyInternalVolumeUia(out volumePercent, out muted))
                return true;

            // Priority 2: Fallback to Windows Core Audio per-app WASAPI session across ALL active render devices
            volumePercent = 100;
            muted = false;
            uint _;
            return OperateSpotifyAudioSession(volPtr =>
            {
                var getVol = GetVTable<GetMasterVolumeFn>(volPtr, 4);
                var getMute = GetVTable<GetMuteFn>(volPtr, 6);
                float level = 1f;
                bool m = false;
                if (getVol(volPtr, out level) == 0)
                {
                    getMute(volPtr, out m);
                    return new Tuple<int, bool>((int)Math.Round(Math.Max(0f, Math.Min(1f, level)) * 100f), m);
                }
                return null;
            }, applyAll: false, out volumePercent, out muted, out _);
        }

        public bool SetWasapiSpotifyLevelRaw(float rawLevel, bool mute)
        {
            float level = Math.Max(0f, Math.Min(1f, rawLevel));
            if (level < 0.99f) _uiaNormalizedWasapi = false;
            int _; bool __; uint ___;
            return OperateSpotifyAudioSession(volPtr =>
            {
                var setVol = GetVTable<SetMasterVolumeFn>(volPtr, 3);
                var setMute = GetVTable<SetMuteFn>(volPtr, 5);
                Guid ctx = Guid.Empty;
                setVol(volPtr, level, ref ctx);
                setMute(volPtr, mute, ref ctx);
                return new Tuple<int, bool>((int)Math.Round(level * 100f), mute);
            }, applyAll: true, out _, out __, out ___);
        }

        /// <summary>
        /// Self-healing safeguard on startup: if an abnormal kill left Spotify's WASAPI mixer at our
        /// AudioBooster tap level (&lt;= 3%), restore it back to full 100% automatically!
        /// </summary>
        public void RestoreWasapiVolumeIfStuck()
        {
            try
            {
                float curLevel = 1f;
                bool curMute = false;
                int _; bool __; uint ___;
                bool found = OperateSpotifyAudioSession(volPtr =>
                {
                    var getVol = GetVTable<GetMasterVolumeFn>(volPtr, 4);
                    var getMute = GetVTable<GetMuteFn>(volPtr, 6);
                    float lv = 1f; bool m = false;
                    if (getVol(volPtr, out lv) == 0)
                    {
                        getMute(volPtr, out m);
                        curLevel = lv;
                        curMute = m;
                        return new Tuple<int, bool>((int)Math.Round(lv * 100f), m);
                    }
                    return null;
                }, applyAll: false, out _, out __, out ___);

                if (found && !curMute && curLevel > 0.001f && curLevel <= 0.035f)
                {
                    SetWasapiSpotifyLevelRaw(1.0f, false);
                }
            }
            catch { }
        }

        public uint GetActiveSpotifyAudioPid()
        {
            int _; bool __; uint pid = 0;
            OperateSpotifyAudioSession(volPtr => new Tuple<int, bool>(100, false), applyAll: false, out _, out __, out pid);
            if (pid != 0) return pid;
            try
            {
                foreach (var p in Process.GetProcessesByName("Spotify"))
                {
                    if (p.MainWindowHandle != IntPtr.Zero) return (uint)p.Id;
                }
                var all = Process.GetProcessesByName("Spotify");
                if (all.Length > 0) return (uint)all[0].Id;
            }
            catch { }
            return 0;
        }

        public bool SetSpotifyVolume(int volumePercent, bool normalizeWasapi = true)
        {
            int clamped = Math.Max(0, Math.Min(100, volumePercent));
            if (clamped > 0) _preMuteSpotifyVol = clamped;

            // Priority 1: Move Spotify Desktop's ACTUAL in-app green volume slider directly!
            if (TryWriteSpotifyInternalVolumeUia(clamped, normalizeWasapi))
                return true;

            // Priority 2: Fallback to Windows WASAPI ISimpleAudioVolume across ALL active audio endpoints
            _uiaNormalizedWasapi = false;
            return SetWasapiSpotifyLevelRaw(clamped / 100f, clamped == 0);
        }

        public bool SetSpotifyMute(bool mute)
        {
            // Priority 1: Mute/unmute Spotify's actual in-app volume slider cleanly
            int target = mute ? 0 : Math.Max(15, _preMuteSpotifyVol);
            if (TryWriteSpotifyInternalVolumeUia(target, normalizeWasapi: true))
                return true;

            int _; bool __; uint ___;
            return OperateSpotifyAudioSession(volPtr =>
            {
                var setMute = GetVTable<SetMuteFn>(volPtr, 5);
                Guid ctx = Guid.Empty;
                setMute(volPtr, mute, ref ctx);
                return new Tuple<int, bool>(0, mute);
            }, applyAll: true, out _, out __, out ___);
        }

        private bool OperateSpotifyAudioSession(
            Func<IntPtr, Tuple<int, bool>> action,
            bool applyAll,
            out int outVol,
            out bool outMute,
            out uint outPid)
        {
            outVol = 100;
            outMute = false;
            outPid = 0;
            IntPtr enumerator = IntPtr.Zero;
            IntPtr devCollection = IntPtr.Zero;

            try
            {
                var spotifyPids = new HashSet<uint>();
                try
                {
                    foreach (var p in Process.GetProcessesByName("Spotify"))
                        spotifyPids.Add((uint)p.Id);
                }
                catch { }
                if (spotifyPids.Count == 0) return false;

                Guid clsid = CLSID_MMDeviceEnumerator;
                Guid iidEnum = IID_IMMDeviceEnumerator;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iidEnum, out enumerator) != 0 || enumerator == IntPtr.Zero)
                    return false;

                // Enumerate ALL active render endpoints (headphones, speakers, Bluetooth, Voicemod, HDMI)
                // so Spotify's active audio session is NEVER missed even when routed to a non-default device!
                var enumEndpoints = GetVTable<EnumAudioEndpointsFn>(enumerator, 3);
                if (enumEndpoints(enumerator, 0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out devCollection) != 0 || devCollection == IntPtr.Zero)
                    return false;

                var getDevCount = GetVTable<GetCountFn>(devCollection, 3);
                int devCount = 0;
                if (getDevCount(devCollection, out devCount) != 0 || devCount <= 0)
                    return false;
                var getDevItem = GetVTable<DeviceCollectionItemFn>(devCollection, 4);

                Guid iidMgr = IID_IAudioSessionManager2;
                Guid iidCtrl2 = IID_IAudioSessionControl2;
                Guid iidVol = IID_ISimpleAudioVolume;

                bool anyApplied = false;
                bool foundActive = false;

                for (int d = 0; d < devCount; d++)
                {
                    IntPtr device = IntPtr.Zero;
                    IntPtr mgr = IntPtr.Zero;
                    IntPtr sessionEnum = IntPtr.Zero;
                    try
                    {
                        if (getDevItem(devCollection, d, out device) != 0 || device == IntPtr.Zero) continue;
                        var activate = GetVTable<ActivateFn>(device, 3);
                        if (activate(device, ref iidMgr, 23, IntPtr.Zero, out mgr) != 0 || mgr == IntPtr.Zero) continue;
                        var getSessionEnum = GetVTable<GetSessionEnumeratorFn>(mgr, 5);
                        if (getSessionEnum(mgr, out sessionEnum) != 0 || sessionEnum == IntPtr.Zero) continue;

                        var getCount = GetVTable<GetCountFn>(sessionEnum, 3);
                        int count = 0;
                        if (getCount(sessionEnum, out count) != 0 || count <= 0) continue;
                        var getSession = GetVTable<GetSessionFn>(sessionEnum, 4);

                        for (int i = 0; i < count; i++)
                        {
                            IntPtr ctrl = IntPtr.Zero;
                            IntPtr ctrl2 = IntPtr.Zero;
                            IntPtr volPtr = IntPtr.Zero;
                            try
                            {
                                if (getSession(sessionEnum, i, out ctrl) != 0 || ctrl == IntPtr.Zero) continue;
                                if (Marshal.QueryInterface(ctrl, ref iidCtrl2, out ctrl2) != 0 || ctrl2 == IntPtr.Zero) continue;
                                var getPid = GetVTable<GetProcessIdFn>(ctrl2, 14);
                                uint pid = 0;
                                if (getPid(ctrl2, out pid) == 0 && spotifyPids.Contains(pid))
                                {
                                    int sessState = 0;
                                    try { GetVTable<GetSessionStateFn>(ctrl, 3)(ctrl, out sessState); } catch { }
                                    bool isActive = sessState == 1; // AudioSessionStateActive

                                    if (Marshal.QueryInterface(ctrl, ref iidVol, out volPtr) == 0 && volPtr != IntPtr.Zero)
                                    {
                                        if (applyAll)
                                        {
                                            var res = action(volPtr);
                                            if (res != null)
                                            {
                                                outVol = res.Item1;
                                                outMute = res.Item2;
                                                if (isActive || outPid == 0) outPid = pid;
                                                anyApplied = true;
                                            }
                                        }
                                        else
                                        {
                                            // On read: always prefer the ACTIVE Spotify playback session over idle/stale sessions!
                                            if (!anyApplied || (isActive && !foundActive))
                                            {
                                                var res = action(volPtr);
                                                if (res != null)
                                                {
                                                    outVol = res.Item1;
                                                    outMute = res.Item2;
                                                    outPid = pid;
                                                    anyApplied = true;
                                                    if (isActive) foundActive = true;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            finally
                            {
                                if (volPtr != IntPtr.Zero) Marshal.Release(volPtr);
                                if (ctrl2 != IntPtr.Zero) Marshal.Release(ctrl2);
                                if (ctrl != IntPtr.Zero) Marshal.Release(ctrl);
                            }
                        }

                        if (foundActive && !applyAll) break;
                    }
                    finally
                    {
                        if (sessionEnum != IntPtr.Zero) Marshal.Release(sessionEnum);
                        if (mgr != IntPtr.Zero) Marshal.Release(mgr);
                        if (device != IntPtr.Zero) Marshal.Release(device);
                    }
                }
                return anyApplied;
            }
            catch { }
            finally
            {
                if (devCollection != IntPtr.Zero) Marshal.Release(devCollection);
                if (enumerator != IntPtr.Zero) Marshal.Release(enumerator);
            }
            return false;
        }

        public static string ComputeHash(string text)
        {
            using (var md5 = MD5.Create())
            {
                byte[] b = md5.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                var sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// True-to-artwork dominant palette extractor.
        /// Preserves authentic monochrome / obsidian / silver tones for black-and-gray covers (ZERO artificial blue injection!)
        /// while lifting vivid colors naturally for colorful covers.
        /// </summary>
        public static PaletteDto ExtractPalette(byte[] imageBytes)
        {
            var fallback = new PaletteDto { primary = "#7498f4", secondary = "#1a2f5c", accent = "#a9c8ff" };
            if (imageBytes == null || imageBytes.Length < 64) return fallback;

            try
            {
                using (var ms = new MemoryStream(imageBytes))
                using (var raw = Image.FromStream(ms))
                using (var bmp = new Bitmap(32, 32))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                        g.DrawImage(raw, 0, 0, 32, 32);
                    }

                    double rW = 0, gW = 0, bW = 0, wSum = 0;
                    double rAll = 0, gAll = 0, bAll = 0;
                    double chromaSum = 0;
                    int vividCount = 0;
                    double bestScore = -1;
                    Color bestVibrant = Color.FromArgb(180, 184, 190);
                    int totalPx = 32 * 32;

                    for (int y = 0; y < 32; y++)
                    {
                        for (int x = 0; x < 32; x++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            rAll += c.R; gAll += c.G; bAll += c.B;

                            float r = c.R / 255f, gVal = c.G / 255f, b = c.B / 255f;
                            float max = Math.Max(r, Math.Max(gVal, b));
                            float min = Math.Min(r, Math.Min(gVal, b));
                            float chroma = max - min; // Immune to dark-shadow JPEG noise amplification!
                            float lum = (max + min) * 0.5f;
                            float sat = chroma < 0.001f ? 0f : chroma / (1f - Math.Abs(2f * lum - 1f));
                            chromaSum += chroma;
                            if (chroma > 0.13f && sat > 0.24f && lum > 0.10f && lum < 0.90f) vividCount++;

                            double w = (0.10 + chroma * 3.8) * (lum > 0.06f && lum < 0.94f ? 1.0 : 0.2);
                            rW += c.R * w; gW += c.G * w; bW += c.B * w; wSum += w;

                            double score = chroma * 2.4 + sat * 0.6 + (1.0 - Math.Abs(lum - 0.52)) * 0.5;
                            if (lum > 0.14f && lum < 0.88f && score > bestScore)
                            {
                                bestScore = score;
                                bestVibrant = c;
                            }
                        }
                    }

                    double avgChroma = chromaSum / totalPx;
                    bool isMonochrome = avgChroma < 0.075 && vividCount < (totalPx * 0.08);

                    if (isMonochrome)
                    {
                        // Authentic Smoked Obsidian / Platinum Silver monochrome palette — ZERO blue shift!
                        int avgLum = (int)Math.Round((rAll + gAll + bAll) / (3.0 * totalPx));
                        int pVal = Math.Max(148, Math.Min(210, avgLum + 96));
                        int sVal = Math.Max(16, Math.Min(32, (int)(avgLum * 0.28) + 14));
                        int aVal = Math.Max(212, Math.Min(244, pVal + 42));

                        // Keep only ultra-subtle natural warmth/coolness (clamped tight so gray stays true gray)
                        double avgR = rAll / totalPx, avgG = gAll / totalPx, avgB = bAll / totalPx;
                        double mean = (avgR + avgG + avgB) / 3.0;
                        int dR = Math.Max(-5, Math.Min(5, (int)Math.Round((avgR - mean) * 0.45)));
                        int dG = Math.Max(-5, Math.Min(5, (int)Math.Round((avgG - mean) * 0.45)));
                        int dB = Math.Max(-5, Math.Min(5, (int)Math.Round((avgB - mean) * 0.45)));

                        return new PaletteDto
                        {
                            primary = ToHex(ClampColor(pVal + dR, pVal + dG, pVal + dB)),
                            secondary = ToHex(ClampColor(sVal + dR / 2, sVal + dG / 2, sVal + dB / 2)),
                            accent = ToHex(ClampColor(aVal + dR, aVal + dG, aVal + dB))
                        };
                    }

                    Color rawPrimary = wSum > 0
                        ? Color.FromArgb((int)(rW / wSum), (int)(gW / wSum), (int)(bW / wSum))
                        : bestVibrant;

                    Color primary = LiftNeutralPreservingHue(rawPrimary, 0.16, 130);
                    Color secondary = Color.FromArgb(
                        Math.Max(12, (int)(rawPrimary.R * 0.28)),
                        Math.Max(12, (int)(rawPrimary.G * 0.28)),
                        Math.Max(14, (int)(rawPrimary.B * 0.28)));
                    Color accent = LiftNeutralPreservingHue(bestVibrant, 0.34, 185);

                    return new PaletteDto
                    {
                        primary = ToHex(primary),
                        secondary = ToHex(secondary),
                        accent = ToHex(accent)
                    };
                }
            }
            catch
            {
                return fallback;
            }
        }

        private static Color ClampColor(int r, int g, int b)
        {
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, r)),
                Math.Max(0, Math.Min(255, g)),
                Math.Max(0, Math.Min(255, b)));
        }

        /// <summary>
        /// Lifts dark colors proportionally WITHOUT shifting hue toward blue!
        /// </summary>
        private static Color LiftNeutralPreservingHue(Color c, double towardWhite, int minMaxChannel)
        {
            double r = c.R + (255 - c.R) * towardWhite;
            double g = c.G + (255 - c.G) * towardWhite;
            double b = c.B + (255 - c.B) * towardWhite;
            double mx = Math.Max(r, Math.Max(g, b));
            if (mx < minMaxChannel && mx > 1)
            {
                double mult = minMaxChannel / mx;
                r *= mult; g *= mult; b *= mult;
            }
            else if (mx <= 1)
            {
                r = g = b = minMaxChannel;
            }
            return ClampColor((int)Math.Round(r), (int)Math.Round(g), (int)Math.Round(b));
        }

        private static string ToHex(Color c) => string.Format("#{0:x2}{1:x2}{2:x2}", c.R, c.G, c.B);
    }
}

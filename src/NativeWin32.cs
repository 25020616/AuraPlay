using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AuraPlay
{
    internal static class NativeWin32
    {
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const uint WS_CHILD = 0x40000000;
        public const uint WS_POPUP = 0x80000000;
        public const uint WS_VISIBLE = 0x10000000;
        public const uint WS_CLIPSIBLINGS = 0x04000000;
        public const uint WS_CLIPCHILDREN = 0x02000000;
        public const uint WS_CAPTION = 0x00C00000;
        public const uint WS_THICKFRAME = 0x00040000;

        public const uint WS_EX_TRANSPARENT = 0x00000020;
        public const uint WS_EX_TOOLWINDOW = 0x00000080;
        public const uint WS_EX_LAYERED = 0x00080000;
        public const uint WS_EX_NOACTIVATE = 0x08000000;
        public const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const uint LWA_ALPHA = 0x00000002;
        public const uint SMTO_NORMAL = 0x0000;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;

        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 0x0002;
        public const int WM_HOTKEY = 0x0312;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;

        public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        public const uint GW_HWNDPREV = 3;
        public const uint GW_OWNER = 4;
        public const uint LSFW_LOCK = 1;
        public const uint LSFW_UNLOCK = 2;
        public const uint RDW_INVALIDATE = 0x0001;
        public const uint RDW_ERASE = 0x0004;
        public const uint RDW_ALLCHILDREN = 0x0080;
        public const uint RDW_FRAME = 0x0400;

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_UNICODE = 0x0004;

        public const ushort VK_BACK = 0x08;
        public const ushort VK_RETURN = 0x0D;
        public const ushort VK_SHIFT = 0x10;
        public const ushort VK_CONTROL = 0x11;
        public const ushort VK_MENU = 0x12;
        public const ushort VK_ESCAPE = 0x1B;
        public const ushort VK_DOWN = 0x28;
        public const ushort VK_A = 0x41;
        public const ushort VK_K = 0x4B;
        public const ushort VK_L = 0x4C;

        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;

        public const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic

        public const uint SPI_SETDESKWALLPAPER = 0x0014;
        public const uint SPIF_SENDCHANGE = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static float GetWindowDpi(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint d = GetDpiForWindow(hwnd);
                    if (d >= 72 && d <= 480) return d;
                }
            }
            catch { }
            try
            {
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                    if (g.DpiX >= 72f) return g.DpiX;
            }
            catch { }
            return 96f;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowExW(IntPtr hWndParent, IntPtr hWndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_RESTORE = 9;

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(uint dwProcessId);

        [DllImport("user32.dll")]
        public static extern bool LockSetForegroundWindow(uint uLockCode);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        /// <summary>
        /// Shapes a borderless WinForms + WebView2 window (like the floating Mini-Player) into a
        /// generous custom rounded pill/squircle beyond Windows 11's tiny 8px default DWMWCP_ROUND!
        /// </summary>
        public static void ApplyCustomRoundedRegion(IntPtr hwnd, int width, int height, int cornerRadiusPx)
        {
            if (hwnd == IntPtr.Zero || width <= 0 || height <= 0) return;
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int noRound = DWMWCP_DONOTROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
                int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));

                int diam = Math.Max(8, cornerRadiusPx * 2);
                IntPtr hrgn = CreateRoundRectRgn(0, 0, width + 1, height + 1, diam, diam);
                if (hrgn != IntPtr.Zero)
                {
                    if (SetWindowRgn(hwnd, hrgn, true) == 0)
                        DeleteObject(hrgn);
                }
            }
            catch { }
        }

        public static void ApplyDarkGlassFrame(IntPtr hwnd, bool rounded, bool acrylic, int borderColorBgr = 0x002E2C2A)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int corner = rounded ? DWMWCP_ROUND : DWMWCP_DONOTROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                int border = borderColorBgr;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));

                if (acrylic)
                {
                    int backdrop = DWMSBT_TRANSIENTWINDOW;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                }
            }
            catch { }
        }

        public static void BringWindowToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                IntPtr fg = GetForegroundWindow();
                uint fgPid;
                uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
                uint tgtPid;
                uint tgtThread = GetWindowThreadProcessId(hwnd, out tgtPid);
                uint curThread = GetCurrentThreadId();
                bool attachedFg = false;
                bool attachedTgt = false;
                if (fgThread != 0 && fgThread != curThread)
                    attachedFg = AttachThreadInput(curThread, fgThread, true);
                if (tgtThread != 0 && tgtThread != curThread && tgtThread != fgThread)
                    attachedTgt = AttachThreadInput(curThread, tgtThread, true);
                try
                {
                    if (tgtPid != 0) AllowSetForegroundWindow(tgtPid);
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                }
                finally
                {
                    if (attachedTgt) AttachThreadInput(curThread, tgtThread, false);
                    if (attachedFg) AttachThreadInput(curThread, fgThread, false);
                }
            }
            catch { }
        }

        public static void SetWindowTopMost(IntPtr hwnd, bool topMost)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                SetWindowPos(hwnd, topMost ? HWND_TOPMOST : HWND_NOTOPMOST,
                    0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch { }
        }

        /// <summary>
        /// Places targetHwnd strictly behind anchorHwnd in Z-order without activating either window.
        /// Used after Spotify UIA volume writes so a non-minimized Spotify window NEVER overlays AuraPlay.
        /// </summary>
        public static void PlaceWindowBehind(IntPtr targetHwnd, IntPtr anchorHwnd)
        {
            if (targetHwnd == IntPtr.Zero || anchorHwnd == IntPtr.Zero || targetHwnd == anchorHwnd) return;
            if (!IsWindow(targetHwnd) || !IsWindow(anchorHwnd)) return;
            try
            {
                SetWindowPos(targetHwnd, anchorHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch { }
        }

        public static void SetDwmTransitionsDisabled(IntPtr hwnd, bool disabled)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                int val = disabled ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref val, sizeof(int));
            }
            catch { }
        }

        public static HashSet<uint> GetSpotifyPids()
        {
            var pids = new HashSet<uint>();
            try
            {
                foreach (var p in Process.GetProcessesByName("Spotify"))
                    pids.Add((uint)p.Id);
            }
            catch { }
            return pids;
        }

        /// <summary>
        /// Finds the true top-level Spotify Desktop UI window (Chrome_WidgetWin_1/0),
        /// working reliably even when Spotify is minimized to Taskbar OR hidden in System Tray!
        /// </summary>
        public static IntPtr FindSpotifyWindow(out HashSet<uint> spotifyPids)
        {
            spotifyPids = GetSpotifyPids();
            if (spotifyPids.Count == 0) return IntPtr.Zero;

            var pids = spotifyPids;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = -1;

            EnumWindows((h, lp) =>
            {
                try
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (!pids.Contains(pid)) return true;

                    // Ignore owned popup / tooltip / helper windows
                    if (GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;

                    var clsSb = new StringBuilder(128);
                    GetClassNameW(h, clsSb, clsSb.Capacity);
                    string cls = clsSb.ToString();
                    if (!cls.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase))
                        return true;

                    long style = GetWindowLongPtr(h, GWL_STYLE).ToInt64();
                    long exStyle = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
                    if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

                    bool visible = IsWindowVisible(h);
                    bool iconic = IsIconic(h);
                    bool hasMainFrame = (style & (WS_CAPTION | WS_THICKFRAME)) != 0;

                    var titleSb = new StringBuilder(256);
                    GetWindowTextW(h, titleSb, titleSb.Capacity);
                    string title = titleSb.ToString().Trim();

                    RECT r;
                    int area = 0;
                    if (GetWindowRect(h, out r))
                    {
                        int w = Math.Max(0, r.Right - r.Left);
                        int hPx = Math.Max(0, r.Bottom - r.Top);
                        area = w * hPx;
                    }

                    // Skip 0x0 invisible Chromium message-only / GPU helper windows without main frame or title
                    if (!visible && !iconic && !hasMainFrame && string.IsNullOrEmpty(title))
                        return true;

                    int score = 0;
                    if (cls.Equals("Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase)) score += 30;
                    if (visible) score += 25;
                    if (iconic) score += 18;
                    if (hasMainFrame) score += 22;
                    if (!string.IsNullOrEmpty(title)) score += 20;
                    if (title.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) score += 10;
                    if (area >= 400 * 300) score += 15;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestHwnd = h;
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return bestHwnd;
        }

        public static bool IsProcessWindowForeground(HashSet<uint> targetPids)
        {
            if (targetPids == null || targetPids.Count == 0) return false;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                return targetPids.Contains(fgPid);
            }
            catch { return false; }
        }

        public static bool FocusWindowForInput(IntPtr hwnd, HashSet<uint> targetPids)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;

            BringWindowToFront(hwnd);
            for (int i = 0; i < 6; i++)
            {
                if (IsProcessWindowForeground(targetPids)) return true;
                Thread.Sleep(25);
            }

            // Fallback: tap Alt key briefly to release Windows Foreground Lock, then re-focus!
            try
            {
                SendKey(VK_MENU, false);
                Thread.Sleep(20);
                BringWindowToFront(hwnd);
                for (int i = 0; i < 6; i++)
                {
                    if (IsProcessWindowForeground(targetPids)) return true;
                    Thread.Sleep(25);
                }
            }
            catch { }

            return IsProcessWindowForeground(targetPids);
        }

        private static INPUT MakeKeyInput(ushort vk, bool keyUp, bool extended)
        {
            uint flags = 0;
            if (extended) flags |= KEYEVENTF_EXTENDEDKEY;
            if (keyUp) flags |= KEYEVENTF_KEYUP;
            ushort scan = (ushort)MapVirtualKeyW(vk, 0);
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scan,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        public static bool SendKey(ushort vk, bool extended = false)
        {
            int sz = Marshal.SizeOf(typeof(INPUT));
            var down = new[] { MakeKeyInput(vk, false, extended) };
            var up = new[] { MakeKeyInput(vk, true, extended) };
            uint s1 = SendInput(1, down, sz);
            Thread.Sleep(18);
            uint s2 = SendInput(1, up, sz);
            return s1 == 1 && s2 == 1;
        }

        public static bool SendKeyCombo(ushort modifierVk, ushort keyVk, bool extendedKey = false)
        {
            int sz = Marshal.SizeOf(typeof(INPUT));
            uint s1 = SendInput(1, new[] { MakeKeyInput(modifierVk, false, false) }, sz);
            Thread.Sleep(20);
            uint s2 = SendInput(1, new[] { MakeKeyInput(keyVk, false, extendedKey) }, sz);
            Thread.Sleep(20);
            uint s3 = SendInput(1, new[] { MakeKeyInput(keyVk, true, extendedKey) }, sz);
            Thread.Sleep(20);
            uint s4 = SendInput(1, new[] { MakeKeyInput(modifierVk, true, false) }, sz);
            return s1 == 1 && s2 == 1 && s3 == 1 && s4 == 1;
        }

        /// <summary>
        /// Types Unicode text directly via KEYEVENTF_UNICODE (VK_PACKET) — ZERO Clipboard touch
        /// and 100% immune to Vietnamese IME (UniKey / EVKey / Telex) character mangling!
        /// </summary>
        public static bool SendUnicodeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            int sz = Marshal.SizeOf(typeof(INPUT));
            var inputs = new INPUT[text.Length * 2];
            int idx = 0;
            for (int i = 0; i < text.Length; i++)
            {
                ushort ch = text[i];
                inputs[idx++] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new INPUTUNION
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = ch,
                            dwFlags = KEYEVENTF_UNICODE,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };
                inputs[idx++] = new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new INPUTUNION
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = 0,
                            wScan = ch,
                            dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                            time = 0,
                            dwExtraInfo = IntPtr.Zero
                        }
                    }
                };
            }
            uint sent = SendInput((uint)inputs.Length, inputs, sz);
            return sent == (uint)inputs.Length;
        }

        public static void BeginWindowDrag(IntPtr hwnd)
        {
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch { }
        }

        /// <summary>
        /// Attaches a Win32/WinForms window directly into the Windows Desktop wallpaper layer,
        /// supporting both Windows 11 24H2/25H2 Raised Desktop (Progman + WS_EX_LAYERED beneath SHELLDLL_DefView)
        /// and Legacy Windows 10 / older Win11 WorkerW.
        /// </summary>
        public static string AttachWindowToDesktop(IntPtr hwnd, int screenX, int screenY, int width, int height)
        {
            if (hwnd == IntPtr.Zero) return "InvalidHandle";

            IntPtr progman = FindWindowW("Progman", null);
            if (progman == IntPtr.Zero) return "ProgmanNotFound";

            // Wake up the desktop wallpaper WorkerW layer
            UIntPtr result;
            SendMessageTimeoutW(progman, 0x052C, new UIntPtr(0x0D), new IntPtr(0x01),
                SMTO_NORMAL | SMTO_ABORTIFHUNG, 1500, out result);
            SendMessageTimeoutW(progman, 0x052C, UIntPtr.Zero, IntPtr.Zero,
                SMTO_NORMAL | SMTO_ABORTIFHUNG, 1500, out result);

            // Detect Windows 11 24H2 / 25H2 (Build 26100/26300+) Raised Desktop
            IntPtr shellView = FindWindowExW(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr childWorkerW = FindWindowExW(progman, IntPtr.Zero, "WorkerW", null);
            long progEx = GetWindowLongPtr(progman, GWL_EXSTYLE).ToInt64();
            bool isWin11Raised = (shellView != IntPtr.Zero && childWorkerW != IntPtr.Zero) ||
                                 ((progEx & WS_EX_NOREDIRECTIONBITMAP) != 0 && shellView != IntPtr.Zero);

            if (isWin11Raised)
            {
                long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                style = (style & ~(long)WS_POPUP) | WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN;
                SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));

                long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                exStyle |= WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT;
                SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
                SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

                SetParent(hwnd, progman);

                var pt = new POINT { X = screenX, Y = screenY };
                ScreenToClient(progman, ref pt);

                // Place right beneath SHELLDLL_DefView (desktop icons) and above internal WorkerW
                SetWindowPos(hwnd, shellView, pt.X, pt.Y, width, height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED);

                return "Win11_RaisedDesktop";
            }

            // Legacy Windows 10 / Win11 <24H2 WorkerW path
            IntPtr legacyWorkerW = IntPtr.Zero;
            EnumWindows((h, lp) =>
            {
                IntPtr sdv = FindWindowExW(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (sdv != IntPtr.Zero)
                {
                    legacyWorkerW = FindWindowExW(IntPtr.Zero, h, "WorkerW", null);
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            IntPtr targetParent = legacyWorkerW != IntPtr.Zero ? legacyWorkerW : progman;
            long lStyle = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            lStyle = (lStyle & ~(long)WS_POPUP) | WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(lStyle));

            long lEx = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            lEx |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(lEx));

            SetParent(hwnd, targetParent);
            var lpt = new POINT { X = screenX, Y = screenY };
            ScreenToClient(targetParent, ref lpt);
            SetWindowPos(hwnd, IntPtr.Zero, lpt.X, lpt.Y, width, height,
                SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED);

            return legacyWorkerW != IntPtr.Zero ? "Legacy_WorkerW" : "Progman_Fallback";
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        public static void TrimProcessWorkingSet()
        {
            try
            {
                using (var proc = Process.GetCurrentProcess())
                    SetProcessWorkingSetSize(proc.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        public static void RefreshDesktopWallpaper()
        {
            try
            {
                SystemParametersInfoW(SPI_SETDESKWALLPAPER, 0, null, SPIF_SENDCHANGE);
                IntPtr progman = FindWindowW("Progman", null);
                if (progman != IntPtr.Zero)
                {
                    InvalidateRect(progman, IntPtr.Zero, true);
                }
            }
            catch { }
        }
    }
}

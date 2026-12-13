using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AuraPlay
{
    /// <summary>
    /// Single-file zero-Admin native Windows installer for AuraPlay (AuraPlay-Setup.exe).
    /// Extracts the embedded payload.zip into %LOCALAPPDATA%\Programs\AuraPlay,
    /// registers Start Menu (Windows Search + AppUserModelID), optional Desktop shortcut,
    /// App Paths (Win+R -> AuraPlay), and Windows Settings -> Installed Apps (Uninstall).
    /// </summary>
    internal static class InstallerProgram
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int cb);

        [STAThread]
        public static int Main(string[] args)
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }

            bool selfTest = args != null && args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
            if (selfTest) return RunSelfTest();

            bool silent = args != null && args.Any(a =>
                string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase));
            bool noLaunch = args != null && args.Any(a => string.Equals(a, "--no-launch", StringComparison.OrdinalIgnoreCase));
            bool noDesktop = args != null && args.Any(a => string.Equals(a, "--no-desktop", StringComparison.OrdinalIgnoreCase));

            if (silent)
            {
                string err;
                bool ok = InstallCore(!noDesktop, !noLaunch, null, out err);
                Console.WriteLine(ok ? "AuraPlay installed cleanly to: " + WindowsShellRegistration.DefaultInstallDir : "Install failed: " + err);
                return ok ? 0 : 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }

        private static int RunSelfTest()
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                {
                    if (s == null) { Console.WriteLine("[FAIL] payload.zip missing"); return 1; }
                    using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
                    {
                        bool hasExe = zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals("AuraPlay.exe", StringComparison.OrdinalIgnoreCase));
                        bool hasUi = zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals("ui/index.html", StringComparison.OrdinalIgnoreCase));
                        bool hasWv2 = zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals("WebView2Loader.dll", StringComparison.OrdinalIgnoreCase));
                        bool ok = hasExe && hasUi && hasWv2 && zip.Entries.Count >= 40;
                        Console.WriteLine((ok ? "[PASS]" : "[FAIL]") + " AuraPlay-Setup Embedded Payload :: entries=" + zip.Entries.Count);
                        return ok ? 0 : 1;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] Setup selftest error: " + ex.Message);
                return 1;
            }
        }

        internal static bool InstallCore(bool createDesktopShortcut, bool launchAfter, Action<int, string> onProgress, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                onProgress?.Invoke(10, "Closing running AuraPlay instance...");
                try
                {
                    foreach (var p in Process.GetProcessesByName("AuraPlay"))
                    {
                        try { p.Kill(); p.WaitForExit(1800); } catch { }
                    }
                }
                catch { }
                Thread.Sleep(180);

                string installDir = WindowsShellRegistration.DefaultInstallDir;
                Directory.CreateDirectory(installDir);

                onProgress?.Invoke(24, "Extracting AuraPlay files...");
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                {
                    if (stream == null)
                    {
                        errorMessage = "Installer payload is missing.";
                        return false;
                    }

                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        int total = Math.Max(1, zip.Entries.Count);
                        int done = 0;
                        string fullRoot = Path.GetFullPath(installDir);

                        foreach (var entry in zip.Entries)
                        {
                            done++;
                            if (string.IsNullOrEmpty(entry.Name)) continue;

                            string relPath = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                            string destPath = Path.GetFullPath(Path.Combine(fullRoot, relPath));
                            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) continue;

                            string parent = Path.GetDirectoryName(destPath);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                            using (var src = entry.Open())
                            using (var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                src.CopyTo(dst);
                            }

                            if (done % 6 == 0 || done == total)
                            {
                                int pct = 24 + (int)Math.Round((done / (double)total) * 58.0);
                                onProgress?.Invoke(pct, "Installing " + entry.Name + "...");
                            }
                        }
                    }
                }

                string exePath = Path.Combine(installDir, "AuraPlay.exe");
                if (!File.Exists(exePath))
                {
                    errorMessage = "AuraPlay.exe was not found after extraction.";
                    return false;
                }

                onProgress?.Invoke(88, "Registering Start Menu & Windows Search...");
                WindowsShellRegistration.RegisterFullInstallation(exePath, createDesktopShortcut);

                onProgress?.Invoke(100, "Installed! Search \"AuraPlay\" in Start anytime.");

                if (launchAfter)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(exePath)
                        {
                            WorkingDirectory = installDir,
                            UseShellExecute = true
                        });
                    }
                    catch { }
                }

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private sealed class SetupForm : Form
        {
            private readonly CheckBox _chkDesktop;
            private readonly CheckBox _chkLaunch;
            private readonly Label _lblStatus;
            private readonly Button _btnInstall;
            private readonly Button _btnClose;
            private readonly Panel _progressBar;
            private readonly Image _logoImg;
            private int _progressPct;
            private bool _installing;
            private bool _installed;

            public SetupForm()
            {
                bool alreadyInstalled = File.Exists(Path.Combine(WindowsShellRegistration.DefaultInstallDir, "AuraPlay.exe"));

                Text = "AuraPlay Setup";
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.CenterScreen;
                ClientSize = new Size(492, 326);
                BackColor = Color.FromArgb(11, 16, 32);
                ForeColor = Color.FromArgb(236, 243, 255);
                Font = new Font("Segoe UI", 9.5f);
                DoubleBuffered = true;

                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("auraplay.ico"))
                        if (s != null) Icon = new Icon(s);
                }
                catch { }

                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("auraplay-icon.png"))
                        if (s != null) _logoImg = Image.FromStream(s);
                }
                catch { }

                _btnClose = new Button
                {
                    Text = "×",
                    Font = new Font("Segoe UI", 13f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(170, 190, 224),
                    BackColor = Color.Transparent,
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(34, 30),
                    Location = new Point(ClientSize.Width - 44, 12),
                    Cursor = Cursors.Hand,
                    TabStop = false
                };
                _btnClose.FlatAppearance.BorderSize = 0;
                _btnClose.FlatAppearance.MouseOverBackColor = Color.FromArgb(36, 48, 82);
                _btnClose.Click += (s, e) => { if (!_installing) Close(); };
                Controls.Add(_btnClose);

                var lblTitle = new Label
                {
                    Text = "AuraPlay",
                    Font = new Font("Segoe UI Semibold", 20f, FontStyle.Bold),
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(108, 28)
                };
                Controls.Add(lblTitle);

                var lblSub = new Label
                {
                    Text = "Spatial Liquid Glass Spotify Stage · v" + WindowsShellRegistration.AppVersion,
                    Font = new Font("Segoe UI", 9.2f),
                    ForeColor = Color.FromArgb(164, 192, 240),
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(110, 66)
                };
                Controls.Add(lblSub);

                var lblPath = new Label
                {
                    Text = "Install folder: " + WindowsShellRegistration.DefaultInstallDir,
                    Font = new Font("Segoe UI", 8.5f),
                    ForeColor = Color.FromArgb(132, 152, 190),
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    Size = new Size(436, 22),
                    AutoEllipsis = true,
                    Location = new Point(28, 114)
                };
                Controls.Add(lblPath);

                var lblStart = new Label
                {
                    Text = "✓  Automatically adds AuraPlay to Windows Start Menu & Search (zero Admin)",
                    Font = new Font("Segoe UI", 9.0f),
                    ForeColor = Color.FromArgb(169, 212, 255),
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(28, 144)
                };
                Controls.Add(lblStart);

                _chkDesktop = new CheckBox
                {
                    Text = "Create Desktop shortcut",
                    Checked = true,
                    ForeColor = Color.FromArgb(224, 234, 252),
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(30, 174),
                    Cursor = Cursors.Hand
                };
                Controls.Add(_chkDesktop);

                _chkLaunch = new CheckBox
                {
                    Text = "Launch AuraPlay after installation",
                    Checked = true,
                    ForeColor = Color.FromArgb(224, 234, 252),
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(236, 174),
                    Cursor = Cursors.Hand
                };
                Controls.Add(_chkLaunch);

                _progressBar = new Panel
                {
                    Location = new Point(28, 216),
                    Size = new Size(436, 8),
                    BackColor = Color.FromArgb(26, 36, 66)
                };
                _progressBar.Paint += (s, e) =>
                {
                    int w = (int)Math.Round(_progressBar.Width * (_progressPct / 100.0));
                    if (w > 0)
                    {
                        using (var br = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), _progressBar.Height),
                            Color.FromArgb(116, 152, 244), Color.FromArgb(182, 214, 255), 0f))
                            e.Graphics.FillRectangle(br, 0, 0, w, _progressBar.Height);
                    }
                };
                Controls.Add(_progressBar);

                _lblStatus = new Label
                {
                    Text = alreadyInstalled ? "Ready to update your existing AuraPlay installation." : "Ready to install — no administrator rights required.",
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = Color.FromArgb(156, 178, 214),
                    BackColor = Color.Transparent,
                    AutoSize = false,
                    Size = new Size(436, 20),
                    Location = new Point(28, 232)
                };
                Controls.Add(_lblStatus);

                _btnInstall = new Button
                {
                    Text = alreadyInstalled ? "Update AuraPlay" : "Install AuraPlay",
                    Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(10, 16, 34),
                    BackColor = Color.FromArgb(169, 202, 255),
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(436, 44),
                    Location = new Point(28, 262),
                    Cursor = Cursors.Hand
                };
                _btnInstall.FlatAppearance.BorderSize = 0;
                _btnInstall.FlatAppearance.MouseOverBackColor = Color.FromArgb(196, 220, 255);
                _btnInstall.Click += OnInstallClick;
                Controls.Add(_btnInstall);

                MouseDown += OnDragForm;
                lblTitle.MouseDown += OnDragForm;
                lblSub.MouseDown += OnDragForm;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try
                {
                    int dark = 1, round = 2, border = 0x0066422C;
                    DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                    DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
                    DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
                }
                catch { }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(16, 24, 48), Color.FromArgb(8, 11, 22), 135f))
                    g.FillRectangle(bg, ClientRectangle);

                using (var pen = new Pen(Color.FromArgb(64, 150, 192, 255), 1.5f))
                    g.DrawRectangle(pen, 0.5f, 0.5f, ClientSize.Width - 1.5f, ClientSize.Height - 1.5f);

                if (_logoImg != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_logoImg, 28, 24, 68, 68);
                }
            }

            private void OnDragForm(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
            }

            private void OnInstallClick(object sender, EventArgs e)
            {
                if (_installing) return;
                if (_installed) { Close(); return; }

                _installing = true;
                _btnInstall.Enabled = false;
                _btnClose.Enabled = false;
                _chkDesktop.Enabled = false;
                _chkLaunch.Enabled = false;
                _btnInstall.Text = "Installing...";

                bool makeDesktop = _chkDesktop.Checked;
                bool launchAfter = _chkLaunch.Checked;

                Task.Run(() =>
                {
                    string err;
                    bool ok = InstallCore(makeDesktop, launchAfter, (pct, status) =>
                    {
                        try
                        {
                            BeginInvoke((Action)(() =>
                            {
                                _progressPct = pct;
                                _lblStatus.Text = status;
                                _progressBar.Invalidate();
                            }));
                        }
                        catch { }
                    }, out err);

                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _installing = false;
                            _btnClose.Enabled = true;
                            if (ok)
                            {
                                _installed = true;
                                _progressPct = 100;
                                _progressBar.Invalidate();
                                _btnInstall.Enabled = true;
                                _btnInstall.Text = "Done — Close";
                                if (launchAfter)
                                {
                                    // Close installer smoothly after launching AuraPlay
                                    var t = new System.Windows.Forms.Timer { Interval = 950 };
                                    t.Tick += (s2, e2) => { t.Stop(); Close(); };
                                    t.Start();
                                }
                            }
                            else
                            {
                                _lblStatus.Text = "Error: " + err;
                                _lblStatus.ForeColor = Color.FromArgb(253, 164, 175);
                                _btnInstall.Enabled = true;
                                _btnInstall.Text = "Retry Install";
                            }
                        }));
                    }
                    catch { }
                });
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) _logoImg?.Dispose();
                base.Dispose(disposing);
            }
        }
    }
}

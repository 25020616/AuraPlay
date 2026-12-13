using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace AuraPlay
{
    /// <summary>
    /// Native zero-Admin Windows 10/11 application registration:
    ///   1. Sets explicit AppUserModelID ("GiaHuy.AuraPlay") for proper Taskbar & Start pinning
    ///   2. Creates/updates Start Menu shortcut (%APPDATA%\Microsoft\Windows\Start Menu\Programs\AuraPlay.lnk)
    ///      via native COM IShellLinkW + IPropertyStore so Windows Search indexes AuraPlay INSTANTLY!
    ///   3. Registers HKCU App Paths (enables Win+R -> "AuraPlay" & boosts Windows Search ranking)
    ///   4. Registers HKCU Installed Apps / Uninstall entry (Settings -> Apps -> Installed Apps with Option 3 icon)
    /// </summary>
    internal static class WindowsShellRegistration
    {
        public const string AppName = "AuraPlay";
        public const string AppVersion = "1.0.0";
        public const string Publisher = "GiaHuy";
        public const string AppUserModelId = "GiaHuy.AuraPlay";
        public const string AppDescription = "AuraPlay — Spatial Liquid Glass Spotify Stage";
        public const string RepoUrl = "https://github.com/25020616/AuraPlay";

        private static readonly Guid CLSID_ShellLink = new Guid("00021401-0000-0000-C000-000000000046");
        private static readonly Guid FMTID_AppUserModel = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

        private const string AppPathsSubKey = @"Software\Microsoft\Windows\CurrentVersion\App Paths\AuraPlay.exe";
        private const string UninstallSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AuraPlay";
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PROPVARIANT
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr pwszVal;
        }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            int GetCount(out uint cProps);
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            int Commit();
        }

        public static string DefaultInstallDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

        public static string StartMenuShortcutPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

        public static string DesktopShortcutPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

        public static void ApplyProcessAppUserModelId()
        {
            try { SetCurrentProcessExplicitAppUserModelID(AppUserModelId); } catch { }
        }

        public static void NotifyShellChanged()
        {
            try { SHChangeNotify(0x08000000u /* SHCNE_ASSOCCHANGED */, 0x0000u, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        public static bool CreateOrUpdateShortcut(string lnkPath, string targetExePath, string description = AppDescription)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || string.IsNullOrWhiteSpace(targetExePath)) return false;
            IShellLinkW link = null;
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                Type t = Type.GetTypeFromCLSID(CLSID_ShellLink);
                link = (IShellLinkW)Activator.CreateInstance(t);
                link.SetPath(targetExePath);
                link.SetWorkingDirectory(Path.GetDirectoryName(targetExePath) ?? "");
                link.SetDescription(description ?? AppDescription);
                link.SetIconLocation(targetExePath, 0);

                // Stamp System.AppUserModel.ID onto the shortcut so Windows 10/11 Search & Taskbar link it 1:1!
                var propStore = link as IPropertyStore;
                if (propStore != null)
                {
                    var key = new PROPERTYKEY { fmtid = FMTID_AppUserModel, pid = 5 };
                    var pv = new PROPVARIANT { vt = 31 /* VT_LPWSTR */, pwszVal = Marshal.StringToCoTaskMemUni(AppUserModelId) };
                    try
                    {
                        propStore.SetValue(ref key, ref pv);
                        propStore.Commit();
                    }
                    finally
                    {
                        PropVariantClear(ref pv);
                    }
                }

                var file = (IPersistFile)link;
                file.Save(lnkPath, true);
                return File.Exists(lnkPath);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (link != null) { try { Marshal.ReleaseComObject(link); } catch { } }
            }
        }

        public static string ReadShortcutTarget(string lnkPath)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath)) return "";
            IShellLinkW link = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(CLSID_ShellLink);
                link = (IShellLinkW)Activator.CreateInstance(t);
                ((IPersistFile)link).Load(lnkPath, 0);
                var sb = new StringBuilder(520);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch { return ""; }
            finally
            {
                if (link != null) { try { Marshal.ReleaseComObject(link); } catch { } }
            }
        }

        public static void RegisterAppPaths(string targetExePath)
        {
            if (string.IsNullOrWhiteSpace(targetExePath)) return;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(AppPathsSubKey))
                {
                    if (key == null) return;
                    key.SetValue("", targetExePath, RegistryValueKind.String);
                    key.SetValue("Path", Path.GetDirectoryName(targetExePath) ?? "", RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static void RegisterUninstallEntry(string targetExePath)
        {
            if (string.IsNullOrWhiteSpace(targetExePath)) return;
            try
            {
                string installDir = Path.GetDirectoryName(targetExePath) ?? "";
                int sizeKb = ComputeDirectorySizeKb(installDir);

                using (var key = Registry.CurrentUser.CreateSubKey(UninstallSubKey))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", AppName, RegistryValueKind.String);
                    key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
                    key.SetValue("Publisher", Publisher, RegistryValueKind.String);
                    key.SetValue("DisplayIcon", targetExePath + ",0", RegistryValueKind.String);
                    key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    key.SetValue("UninstallString", "\"" + targetExePath + "\" --uninstall", RegistryValueKind.String);
                    key.SetValue("QuietUninstallString", "\"" + targetExePath + "\" --uninstall --quiet", RegistryValueKind.String);
                    key.SetValue("URLInfoAbout", RepoUrl, RegistryValueKind.String);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    if (sizeKb > 0) key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        /// <summary>
        /// Full registration invoked by AuraPlay-Setup.exe: Start Menu + optional Desktop + App Paths + Installed Apps.
        /// </summary>
        public static bool RegisterFullInstallation(string installedExePath, bool createDesktopShortcut)
        {
            bool ok = CreateOrUpdateShortcut(StartMenuShortcutPath, installedExePath);
            if (createDesktopShortcut)
                CreateOrUpdateShortcut(DesktopShortcutPath, installedExePath);
            RegisterAppPaths(installedExePath);
            RegisterUninstallEntry(installedExePath);
            NotifyShellChanged();
            return ok;
        }

        /// <summary>
        /// Self-healing automatic registration run on normal AuraPlay.exe startup:
        /// Ensures Windows Start Menu & Windows Search ALWAYS find AuraPlay even if launched portably,
        /// while respecting an existing installed copy inside %LOCALAPPDATA%\Programs\AuraPlay.
        /// </summary>
        public static void EnsureStartMenuRegistered(string currentExePath)
        {
            if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(currentExePath)) return;
            try
            {
                string existingTarget = ReadShortcutTarget(StartMenuShortcutPath);
                string defaultInstalledExe = Path.Combine(DefaultInstallDir, "AuraPlay.exe");

                bool existingIsInstalledAndValid = !string.IsNullOrEmpty(existingTarget)
                    && File.Exists(existingTarget)
                    && string.Equals(Path.GetFullPath(existingTarget), Path.GetFullPath(defaultInstalledExe), StringComparison.OrdinalIgnoreCase);

                bool currentIsInstalled = string.Equals(
                    Path.GetFullPath(currentExePath),
                    Path.GetFullPath(defaultInstalledExe),
                    StringComparison.OrdinalIgnoreCase);

                // If a valid Setup-installed copy already owns Start Menu and user runs a separate portable build, keep Setup's link intact.
                if (existingIsInstalledAndValid && !currentIsInstalled)
                    return;

                bool needsShortcutUpdate = string.IsNullOrEmpty(existingTarget)
                    || !File.Exists(existingTarget)
                    || !string.Equals(Path.GetFullPath(existingTarget), Path.GetFullPath(currentExePath), StringComparison.OrdinalIgnoreCase);

                if (needsShortcutUpdate)
                {
                    CreateOrUpdateShortcut(StartMenuShortcutPath, currentExePath);
                    NotifyShellChanged();
                }

                RegisterAppPaths(currentExePath);
                if (currentIsInstalled)
                    RegisterUninstallEntry(currentExePath);
            }
            catch { }
        }

        public static void UnregisterAll(string currentExePath, bool deleteInstalledDir)
        {
            try { if (File.Exists(StartMenuShortcutPath)) File.Delete(StartMenuShortcutPath); } catch { }
            try { if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(AppPathsSubKey, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallSubKey, false); } catch { }
            try
            {
                using (var runKey = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true))
                {
                    runKey?.DeleteValue(AppName, false);
                }
            }
            catch { }

            NotifyShellChanged();

            // Safety guard: ONLY auto-delete binaries when uninstalling from %LOCALAPPDATA%\Programs\AuraPlay!
            if (deleteInstalledDir && !string.IsNullOrWhiteSpace(currentExePath))
            {
                try
                {
                    string exeDir = Path.GetFullPath(Path.GetDirectoryName(currentExePath) ?? "");
                    string defDir = Path.GetFullPath(DefaultInstallDir);
                    if (string.Equals(exeDir, defDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(defDir))
                    {
                        var psi = new ProcessStartInfo("cmd.exe",
                            "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + defDir + "\"")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden
                        };
                        Process.Start(psi);
                    }
                }
                catch { }
            }
        }

        private static int ComputeDirectorySizeKb(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
            try
            {
                long total = 0;
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                return (int)Math.Max(1, total / 1024);
            }
            catch { return 0; }
        }
    }
}

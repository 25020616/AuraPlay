using System;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AuraPlay
{
    internal static class WebViewHostHelper
    {
        private static Task<CoreWebView2Environment> _envTask;

        // Lean Chromium arguments: disable unused background networking, updates, sync, extensions,
        // SmartScreen, Translate & MediaRouter to keep WebView2 RAM & background CPU minimal.
        internal const string LeanBrowserArguments =
            "--autoplay-policy=no-user-gesture-required " +
            "--disable-background-networking " +
            "--disable-component-update " +
            "--disable-default-apps " +
            "--disable-sync " +
            "--disable-extensions " +
            "--disable-features=msSmartScreenProtection,msEdgeOnRamp,Translate,OptimizationHints,MediaRouter";

        public static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
        {
            if (_envTask == null)
            {
                var opts = new CoreWebView2EnvironmentOptions(LeanBrowserArguments);
                _envTask = CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2DataDir, opts);
            }
            return _envTask;
        }

        public static async Task ConfigureWebViewAsync(
            WebView2 webView,
            string uiDir,
            EventHandler<CoreWebView2WebMessageReceivedEventArgs> onMessage,
            string startUrl)
        {
            var env = await GetSharedEnvironmentAsync();
            await webView.EnsureCoreWebView2Async(env);

            var core = webView.CoreWebView2;
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;

            core.SetVirtualHostNameToFolderMapping("app.auraplay.local", uiDir, CoreWebView2HostResourceAccessKind.Allow);
            core.SetVirtualHostNameToFolderMapping("cache.auraplay.local", AppPaths.CacheDir, CoreWebView2HostResourceAccessKind.Allow);

            if (onMessage != null)
                core.WebMessageReceived += onMessage;

            core.Navigate(startUrl);
        }
    }
}

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace ApkForge
{
    [StructLayout(LayoutKind.Sequential)]
    public struct WV2_RECT { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler
    {
        [PreserveSig] int Invoke(int errorCode, ICoreWebView2Environment createdEnvironment);
    }

    [ComImport, Guid("6c4819f3-c9b7-4260-8127-c9f5bde7f68c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICoreWebView2CreateCoreWebView2ControllerCompletedHandler
    {
        [PreserveSig] int Invoke(int errorCode, ICoreWebView2Controller createdController);
    }

    [ComImport, Guid("b96d755e-0319-4e92-a296-23436f46a1fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICoreWebView2Environment
    {
        [PreserveSig] int CreateCoreWebView2Controller(IntPtr parentWindow, ICoreWebView2CreateCoreWebView2ControllerCompletedHandler handler);
    }

    [ComImport, Guid("4d00c0d1-9434-4eb6-8078-8697a560334f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICoreWebView2Controller
    {
        [PreserveSig] int get_IsVisible([MarshalAs(UnmanagedType.Bool)] out bool isVisible);
        [PreserveSig] int put_IsVisible([MarshalAs(UnmanagedType.Bool)] bool isVisible);
        [PreserveSig] int get_Bounds(out WV2_RECT bounds);
        [PreserveSig] int put_Bounds(WV2_RECT bounds);
        [PreserveSig] int get_ZoomFactor(out double zoomFactor);
        [PreserveSig] int put_ZoomFactor(double zoomFactor);
        [PreserveSig] int add_ZoomFactorChanged(IntPtr handler, out long token);
        [PreserveSig] int remove_ZoomFactorChanged(long token);
        [PreserveSig] int SetBoundsAndZoomFactor(WV2_RECT bounds, double zoomFactor);
        [PreserveSig] int MoveFocus(int reason);
        [PreserveSig] int add_MoveFocusRequested(IntPtr handler, out long token);
        [PreserveSig] int remove_MoveFocusRequested(long token);
        [PreserveSig] int add_GotFocus(IntPtr handler, out long token);
        [PreserveSig] int remove_GotFocus(long token);
        [PreserveSig] int add_LostFocus(IntPtr handler, out long token);
        [PreserveSig] int remove_LostFocus(long token);
        [PreserveSig] int add_AcceleratorKeyPressed(IntPtr handler, out long token);
        [PreserveSig] int remove_AcceleratorKeyPressed(long token);
        [PreserveSig] int get_ParentWindow(out IntPtr parentWindow);
        [PreserveSig] int put_ParentWindow(IntPtr parentWindow);
        [PreserveSig] int NotifyParentWindowPositionChanged();
        [PreserveSig] int Close();
        [PreserveSig] int get_CoreWebView2(out ICoreWebView2 coreWebView2);
    }

    [ComImport, Guid("76eceacb-0462-4d94-ac83-423a6793775e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICoreWebView2
    {
        [PreserveSig] int get_Settings(out IntPtr settings);
        [PreserveSig] int get_Source([MarshalAs(UnmanagedType.LPWStr)] out string uri);
        [PreserveSig] int Navigate([MarshalAs(UnmanagedType.LPWStr)] string uri);
        [PreserveSig] int NavigateToString([MarshalAs(UnmanagedType.LPWStr)] string htmlContent);
        [PreserveSig] int add_NavigationStarting(IntPtr handler, out long token);
        [PreserveSig] int remove_NavigationStarting(long token);
        [PreserveSig] int add_ContentLoading(IntPtr handler, out long token);
        [PreserveSig] int remove_ContentLoading(long token);
        [PreserveSig] int add_SourceChanged(IntPtr handler, out long token);
        [PreserveSig] int remove_SourceChanged(long token);
        [PreserveSig] int add_HistoryChanged(IntPtr handler, out long token);
        [PreserveSig] int remove_HistoryChanged(long token);
        [PreserveSig] int add_NavigationCompleted(IntPtr handler, out long token);
        [PreserveSig] int remove_NavigationCompleted(long token);
        [PreserveSig] int add_FrameNavigationStarting(IntPtr handler, out long token);
        [PreserveSig] int remove_FrameNavigationStarting(long token);
        [PreserveSig] int add_FrameNavigationCompleted(IntPtr handler, out long token);
        [PreserveSig] int remove_FrameNavigationCompleted(long token);
        [PreserveSig] int add_ScriptDialogOpening(IntPtr handler, out long token);
        [PreserveSig] int remove_ScriptDialogOpening(long token);
        [PreserveSig] int add_PermissionRequested(IntPtr handler, out long token);
        [PreserveSig] int remove_PermissionRequested(long token);
        [PreserveSig] int add_ProcessFailed(IntPtr handler, out long token);
        [PreserveSig] int remove_ProcessFailed(long token);
        [PreserveSig] int AddScriptToExecuteOnDocumentCreated([MarshalAs(UnmanagedType.LPWStr)] string javaScript, IntPtr handler);
        [PreserveSig] int RemoveScriptToExecuteOnDocumentCreated([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int ExecuteScript([MarshalAs(UnmanagedType.LPWStr)] string javaScript, IntPtr handler);
        [PreserveSig] int CapturePreview(int imageFormat, IntPtr imageStream, IntPtr handler);
        [PreserveSig] int Reload();
        [PreserveSig] int PostWebMessageAsJson([MarshalAs(UnmanagedType.LPWStr)] string webMessageAsJson);
        [PreserveSig] int PostWebMessageAsString([MarshalAs(UnmanagedType.LPWStr)] string webMessageAsString);
        [PreserveSig] int add_WebMessageReceived(IntPtr handler, out long token);
        [PreserveSig] int remove_WebMessageReceived(long token);
        [PreserveSig] int CallDevToolsProtocolMethod([MarshalAs(UnmanagedType.LPWStr)] string methodName, [MarshalAs(UnmanagedType.LPWStr)] string parametersAsJson, IntPtr handler);
        [PreserveSig] int get_BrowserProcessId(out uint value);
        [PreserveSig] int get_CanGoBack([MarshalAs(UnmanagedType.Bool)] out bool canGoBack);
        [PreserveSig] int get_CanGoForward([MarshalAs(UnmanagedType.Bool)] out bool canGoForward);
        [PreserveSig] int GoBack();
        [PreserveSig] int GoForward();
    }

    /// <summary>
    /// Zero-dependency Chromium Edge WebView2 host inside an owned, pixel-locked,
    /// AllowsTransparency=False overlay window (eliminates WPF HwndHost airspace invisibility
    /// and renders modern HTML5/CSS3/ES6+ and live HTTPS websites identically to Android Chrome).
    /// Automatically falls back to WPF WebBrowser inside the same visible overlay if WebView2 Runtime is absent.
    /// </summary>
    public sealed class PreviewHostWindow : Window,
        ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler,
        ICoreWebView2CreateCoreWebView2ControllerCompletedHandler
    {

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateEnvFn(
            [MarshalAs(UnmanagedType.Bool)] bool checkRunningInstance,
            int runtimeType,
            [MarshalAs(UnmanagedType.LPWStr)] string userDataFolder,
            IntPtr environmentOptions,
            ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler handler);

        private IntPtr _hwnd;
        private ICoreWebView2Controller _ctrl;
        private ICoreWebView2 _wv;
        private WebBrowser _fallbackBrowser;
        private bool _initStarted;
        private bool _isReady;
        private bool _useFallback;
        private bool _disposed;
        private string _pendingUrl;
        private string _bridgeAppName = "ApkForge App";
        private string _bridgePkgId = "com.apkforge.app";
        private string _bridgeVerName = "1.0";
        private int _bridgeVerCode = 1;

        public event Action<string> EngineReady;
        public string EngineLabel { get { return _useFallback ? "WebBrowser Fallback" : "Chromium WebView2"; } }

        public PreviewHostWindow(Window owner)
        {
            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false; // CRITICAL: enables HwndHost / WebView2 GPU rendering!
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Background = new SolidColorBrush(Color.FromRgb(11, 17, 16));
            Width = 340;
            Height = 560;
            Left = -4000;
            Top = -4000;

            Grid root = new Grid { Background = new SolidColorBrush(Color.FromRgb(11, 17, 16)) };
            root.Children.Add(new TextBlock
            {
                Text = "Loading preview...",
                Foreground = new SolidColorBrush(Color.FromRgb(156, 179, 171)),
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            Content = root;

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                StartWebViewInit();
            };
            SizeChanged += delegate { UpdateWebViewBounds(); };
        }

        private void StartWebViewInit()
        {
            if (_initStarted || _disposed) return;
            _initStarted = true;

            try
            {
                string dll = FindEmbeddedWebViewDll();
                if (!string.IsNullOrEmpty(dll))
                {
                    IntPtr mod = LoadLibrary(dll);
                    if (mod != IntPtr.Zero)
                    {
                        IntPtr proc = GetProcAddress(mod, "CreateWebViewEnvironmentWithOptionsInternal");
                        if (proc != IntPtr.Zero)
                        {
                            CreateEnvFn fn = (CreateEnvFn)Marshal.GetDelegateForFunctionPointer(proc, typeof(CreateEnvFn));
                            string udf = Path.Combine(
                                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "ApkForge", "webview2-cache");
                            Directory.CreateDirectory(udf);
                            int hr = fn(true, 0, udf, IntPtr.Zero, this);
                            if (hr == 0) return;
                        }
                    }
                }
            }
            catch { }

            ActivateFallbackBrowser();
        }

        private void ActivateFallbackBrowser()
        {
            _useFallback = true;
            _isReady = true;
            _fallbackBrowser = new WebBrowser();
            Content = _fallbackBrowser;
            if (EngineReady != null) EngineReady(EngineLabel);
            if (!string.IsNullOrEmpty(_pendingUrl)) Navigate(_pendingUrl);
        }

        int ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler.Invoke(int errorCode, ICoreWebView2Environment env)
        {
            if (_disposed) return 0;
            if (errorCode != 0 || env == null || _hwnd == IntPtr.Zero)
            {
                Dispatcher.BeginInvoke(new Action(ActivateFallbackBrowser));
                return 0;
            }
            int hr = env.CreateCoreWebView2Controller(_hwnd, this);
            if (hr != 0)
            {
                Dispatcher.BeginInvoke(new Action(ActivateFallbackBrowser));
            }
            return 0;
        }

        int ICoreWebView2CreateCoreWebView2ControllerCompletedHandler.Invoke(int errorCode, ICoreWebView2Controller ctrl)
        {
            if (_disposed)
            {
                if (ctrl != null) try { ctrl.Close(); } catch { }
                return 0;
            }
            if (errorCode != 0 || ctrl == null)
            {
                Dispatcher.BeginInvoke(new Action(ActivateFallbackBrowser));
                return 0;
            }
            _ctrl = ctrl;
            _ctrl.get_CoreWebView2(out _wv);
            if (_wv == null)
            {
                Dispatcher.BeginInvoke(new Action(ActivateFallbackBrowser));
                return 0;
            }

            _isReady = true;
            try
            {
                // Mobile Android emulation (brand-free UA + touch support)
                _wv.CallDevToolsProtocolMethod(
                    "Emulation.setUserAgentOverride",
                    "{\"userAgent\":\"Mozilla/5.0 (Linux; Android 14; Mobile) Chrome/131.0.0.0\",\"platform\":\"Android\"}",
                    IntPtr.Zero);
                _wv.CallDevToolsProtocolMethod(
                    "Emulation.setTouchEmulationEnabled",
                    "{\"enabled\":true,\"maxTouchPoints\":5}",
                    IntPtr.Zero);
                _wv.AddScriptToExecuteOnDocumentCreated(BuildBridgeInitScript(), IntPtr.Zero);
            }
            catch { }

            UpdateWebViewBounds();
            try { _ctrl.put_IsVisible(IsVisible); } catch { }
            if (EngineReady != null) EngineReady(EngineLabel);

            if (!string.IsNullOrEmpty(_pendingUrl))
            {
                string u = _pendingUrl;
                _pendingUrl = null;
                Navigate(u);
            }
            return 0;
        }

        public void UpdateBridgeContext(string appName, string pkgId, string verName, int verCode)
        {
            _bridgeAppName = appName ?? "ApkForge App";
            _bridgePkgId = pkgId ?? "com.apkforge.app";
            _bridgeVerName = verName ?? "1.0";
            _bridgeVerCode = Math.Max(1, verCode);
            if (_isReady && !_useFallback && _wv != null)
            {
                try { _wv.ExecuteScript(BuildBridgeUpdateScript(), IntPtr.Zero); } catch { }
            }
        }

        private string BuildBridgeInitScript()
        {
            return
                "(function(){" +
                "window.__AF_META={name:" + JsQuote(_bridgeAppName) + ",pkg:" + JsQuote(_bridgePkgId) + ",ver:" + JsQuote(_bridgeVerName) + ",code:" + _bridgeVerCode + "};" +
                "function showPill(msg){" +
                "  try{var el=document.getElementById('__af_toast');if(!el){el=document.createElement('div');el.id='__af_toast';" +
                "  el.style.cssText='position:fixed;left:50%;bottom:20px;transform:translateX(-50%);background:rgba(16,28,24,0.94);color:#F2F7F5;border:1px solid rgba(52,211,153,0.45);padding:8px 14px;border-radius:999px;font:600 12.5px system-ui,sans-serif;z-index:2147483647;transition:opacity .2s;pointer-events:none;max-width:85%;text-align:center;';" +
                "  document.body.appendChild(el);}el.textContent=String(msg||'');el.style.opacity='1';clearTimeout(el._t);el._t=setTimeout(function(){el.style.opacity='0';},2000);}catch(e){}" +
                "}" +
                "if(!window.ApkForge){window.ApkForge={" +
                "  getVersion:function(){return window.__AF_META.ver;}," +
                "  getVersionCode:function(){return window.__AF_META.code;}," +
                "  getPackageName:function(){return window.__AF_META.pkg;}," +
                "  getAppName:function(){return window.__AF_META.name;}," +
                "  showToast:function(m){showPill(m);}," +
                "  vibrate:function(ms){showPill('Vibrate '+(ms||25)+' ms');}," +
                "  shareText:function(t,x){showPill('Share: '+(x||t||''));}," +
                "  copyText:function(x){try{navigator.clipboard&&navigator.clipboard.writeText(String(x||''));}catch(e){}showPill('Copied');}," +
                "  setStatusBarColor:function(){}" +
                "};}" +
                "})();";
        }

        private string BuildBridgeUpdateScript()
        {
            return "window.__AF_META={name:" + JsQuote(_bridgeAppName) + ",pkg:" + JsQuote(_bridgePkgId) + ",ver:" + JsQuote(_bridgeVerName) + ",code:" + _bridgeVerCode + "};";
        }

        private static string JsQuote(string s)
        {
            return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\"";
        }

        public void Navigate(string url)
        {
            string clean = NormalizeUrl(url);
            if (string.IsNullOrEmpty(clean)) return;
            if (!_isReady)
            {
                _pendingUrl = clean;
                return;
            }
            try
            {
                if (_useFallback)
                {
                    if (_fallbackBrowser != null) _fallbackBrowser.Navigate(clean);
                }
                else if (_wv != null)
                {
                    _wv.Navigate(clean);
                    _wv.ExecuteScript(BuildBridgeUpdateScript(), IntPtr.Zero);
                }
            }
            catch { }
        }

        public void Reload()
        {
            if (!_isReady) return;
            try
            {
                if (_useFallback) { if (_fallbackBrowser != null) _fallbackBrowser.Refresh(); }
                else if (_wv != null) { _wv.Reload(); }
            }
            catch { }
        }

        public void GoBack()
        {
            if (!_isReady) return;
            try
            {
                if (_useFallback) { if (_fallbackBrowser != null && _fallbackBrowser.CanGoBack) _fallbackBrowser.GoBack(); }
                else if (_wv != null) { bool ok; _wv.get_CanGoBack(out ok); if (ok) _wv.GoBack(); }
            }
            catch { }
        }

        public void GoForward()
        {
            if (!_isReady) return;
            try
            {
                if (_useFallback) { if (_fallbackBrowser != null && _fallbackBrowser.CanGoForward) _fallbackBrowser.GoForward(); }
                else if (_wv != null) { bool ok; _wv.get_CanGoForward(out ok); if (ok) _wv.GoForward(); }
            }
            catch { }
        }

        public void SyncToSlot(FrameworkElement slot, FrameworkElement clipHost, bool shouldShow)
        {
            if (_disposed) return;
            if (!shouldShow || slot == null || !slot.IsVisible || slot.ActualWidth < 16 || slot.ActualHeight < 16 || Owner == null || Owner.WindowState == WindowState.Minimized || Owner.Opacity < 0.5)
            {
                SetOverlayVisible(false);
                return;
            }

            try
            {
                PresentationSource ps = PresentationSource.FromVisual(slot);
                if (ps == null || ps.CompositionTarget == null) { SetOverlayVisible(false); return; }
                Matrix toDip = ps.CompositionTarget.TransformFromDevice;
                Point sTl = slot.PointToScreen(new Point(0, 0));
                Point sBr = slot.PointToScreen(new Point(slot.ActualWidth, slot.ActualHeight));

                double leftPx = sTl.X, topPx = sTl.Y, rightPx = sBr.X, botPx = sBr.Y;
                if (clipHost != null && clipHost.IsVisible && clipHost.ActualWidth > 16 && clipHost.ActualHeight > 16)
                {
                    Point cTl = clipHost.PointToScreen(new Point(0, 0));
                    Point cBr = clipHost.PointToScreen(new Point(clipHost.ActualWidth, clipHost.ActualHeight));
                    leftPx = Math.Max(leftPx, cTl.X);
                    topPx = Math.Max(topPx, cTl.Y);
                    rightPx = Math.Min(rightPx, cBr.X);
                    botPx = Math.Min(botPx, cBr.Y);
                }

                if (rightPx - leftPx < 16 || botPx - topPx < 16)
                {
                    SetOverlayVisible(false);
                    return;
                }

                Point dipTl = toDip.Transform(new Point(leftPx, topPx));
                Point dipBr = toDip.Transform(new Point(rightPx, botPx));

                Left = dipTl.X;
                Top = dipTl.Y;
                Width = Math.Max(16, dipBr.X - dipTl.X);
                Height = Math.Max(16, dipBr.Y - dipTl.Y);

                SetOverlayVisible(true);
                UpdateWebViewBoundsExplicit((int)Math.Round(rightPx - leftPx), (int)Math.Round(botPx - topPx));
                if (_ctrl != null) _ctrl.NotifyParentWindowPositionChanged();
            }
            catch
            {
                SetOverlayVisible(false);
            }
        }

        public void SetOverlayVisible(bool visible)
        {
            if (_disposed) return;
            try
            {
                if (visible)
                {
                    if (!IsVisible) Show();
                    if (_ctrl != null) _ctrl.put_IsVisible(true);
                }
                else
                {
                    if (_ctrl != null) _ctrl.put_IsVisible(false);
                    if (IsVisible) Hide();
                }
            }
            catch { }
        }

        private void UpdateWebViewBounds()
        {
            if (_ctrl == null || _disposed) return;
            try
            {
                double scaleX = 1.0, scaleY = 1.0;
                PresentationSource ps = PresentationSource.FromVisual(this);
                if (ps != null && ps.CompositionTarget != null)
                {
                    scaleX = ps.CompositionTarget.TransformToDevice.M11;
                    scaleY = ps.CompositionTarget.TransformToDevice.M22;
                }
                UpdateWebViewBoundsExplicit((int)Math.Round(ActualWidth * scaleX), (int)Math.Round(ActualHeight * scaleY));
            }
            catch { }
        }

        private void UpdateWebViewBoundsExplicit(int pxW, int pxH)
        {
            if (_ctrl == null || _disposed) return;
            try
            {
                _ctrl.put_Bounds(new WV2_RECT { Left = 0, Top = 0, Right = Math.Max(1, pxW), Bottom = Math.Max(1, pxH) });
            }
            catch { }
        }

        public void Shutdown()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (_ctrl != null) { _ctrl.Close(); _ctrl = null; } } catch { }
            _wv = null;
            try { Close(); } catch { }
        }

        public static string NormalizeUrl(string raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "";
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                s = "https://" + s;
            }
            return s;
        }

        public static string DetectWebView2Version()
        {
            try
            {
                string dll = FindEmbeddedWebViewDll();
                if (string.IsNullOrEmpty(dll)) return "none";
                // Path pattern: ...\<version>\EBWebView\x64\EmbeddedBrowserWebView.dll
                DirectoryInfo archDir = Directory.GetParent(dll);
                DirectoryInfo ebDir = archDir != null ? archDir.Parent : null;
                DirectoryInfo verDir = ebDir != null ? ebDir.Parent : null;
                if (verDir != null && !string.IsNullOrEmpty(verDir.Name))
                {
                    string[] parts = verDir.Name.Split('.');
                    if (parts.Length >= 2) return parts[0] + "." + parts[1];
                    return verDir.Name;
                }
                return "present";
            }
            catch { return "unknown"; }
        }

        private static string FindEmbeddedWebViewDll()
        {
            string arch = Environment.Is64BitProcess ? "x64" : "x86";
            // 1. Official Microsoft EdgeUpdate WebView2 Runtime registry keys
            string[] regPaths = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
                @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
            };
            RegistryKey[] hives = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            foreach (RegistryKey hive in hives)
            {
                foreach (string rp in regPaths)
                {
                    try
                    {
                        using (RegistryKey k = hive.OpenSubKey(rp))
                        {
                            if (k == null) continue;
                            string loc = k.GetValue("location") as string;
                            string pv = k.GetValue("pv") as string;
                            if (!string.IsNullOrEmpty(loc) && !string.IsNullOrEmpty(pv))
                            {
                                string cand = Path.Combine(loc, pv, "EBWebView", arch, "EmbeddedBrowserWebView.dll");
                                if (File.Exists(cand)) return cand;
                            }
                        }
                    }
                    catch { }
                }
            }

            // 2. Fallback scan of standard Program Files locations
            string[] bases = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\EdgeWebView\Application"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\EdgeWebView\Application")
            };
            foreach (string b in bases)
            {
                if (!Directory.Exists(b)) continue;
                try
                {
                    string[] dirs = Directory.GetDirectories(b);
                    Array.Sort(dirs);
                    for (int i = dirs.Length - 1; i >= 0; i--)
                    {
                        string cand = Path.Combine(dirs[i], "EBWebView", arch, "EmbeddedBrowserWebView.dll");
                        if (File.Exists(cand)) return cand;
                    }
                }
                catch { }
            }
            return null;
        }
    }
}

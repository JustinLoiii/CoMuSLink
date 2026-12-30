using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CefSharp;
using CefSharp.Wpf;
using ESRI.ArcGIS.Framework;

namespace LinkAgent.View
{
    public partial class LinkAgentWindow : Window, IDisposable
    {
        private readonly IApplication _application;
        private readonly LinkAgent.Application.LinkAgentSettings _settings;
        private readonly LinkAgent.Host.LinkAgentLoopbackServer _server;
        private ChromiumWebBrowser _browser;
        private static bool _cefInitialized;
        private static readonly object CefLock = new object();
        private string _settingsWarning;
        private volatile bool _closed;
        private bool _pageLoadFailed;
        private DispatcherTimer _readinessTimer;
        private DateTime _readinessDeadline;
        private bool _readinessPending;

        public LinkAgentWindow(IApplication application)
        {
            InitializeComponent();
            _application = application;
            var keyPath = Path.Combine(Path.GetDirectoryName(typeof(LinkAgentWindow).Assembly.Location), "Key.json");
            if (!File.Exists(keyPath)) keyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoMuSLink", "LinkAgent", "Key.json");
            try
            {
                _settings = LinkAgent.Application.LinkAgentSettings.Load(keyPath);
            }
            catch (Exception ex)
            {
                // The UI must remain available when the optional DeepSeek key is
                // missing or malformed. Deterministic project/model tools still
                // work without network classification; the warning is shown in
                // the window instead of being swallowed by the COM command.
                var root = Path.GetDirectoryName(keyPath) ?? string.Empty;
                _settings = new LinkAgent.Application.LinkAgentSettings
                {
                    KeyFilePath = keyPath,
                    DeepSeekApiKey = string.Empty,
                    DeepSeekBaseUrl = "https://api.deepseek.com",
                    DeepSeekModel = "deepseek-chat",
                    RequestTimeoutSeconds = 120,
                    ModelRunTimeoutSeconds = 86400,
                    AllowedExternalDataRoot = null,
                    EventLogPath = Path.Combine(root, "AgentData", "events.jsonl"),
                    PlanLogPath = Path.Combine(root, "AgentData", "plans.jsonl")
                };
                _settingsWarning = "Key.json 不可用，已切换为本地确定性模式：" + ex.Message;
            }
            _server = new LinkAgent.Host.LinkAgentLoopbackServer(_application, _settings);
            try
            {
                _server.Start();
            }
            catch
            {
                _server.Dispose();
                throw;
            }
            StatusText.Text = string.IsNullOrEmpty(_settingsWarning) ? "Connected" : "Local mode";
            if (!string.IsNullOrEmpty(_settingsWarning)) LoadingText.Text = _settingsWarning;
            Closed += OnClosed;
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            if (_closed) return;
            // Do not block ArcMap's command callback while native Chromium starts.
            Dispatcher.BeginInvoke(new Action(InitializeBrowserSafely), DispatcherPriority.ApplicationIdle);
        }

        private void InitializeBrowserSafely()
        {
            if (_closed) return;
            try
            {
                StatusText.Text = "Starting browser…";
                InitializeBrowser();
                // The browser constructor only starts navigation. Keep the
                // loading overlay until its resources finish loading.
                LoadingText.Text = "正在加载 Agent 页面…";
            }
            catch (Exception ex)
            {
                // Native CefSharp failures must remain inside the Agent window and never
                // escape through the ArcMap COM command callback.
                StatusText.Text = "Browser unavailable";
                LoadingText.Text = "Agent 浏览器启动失败。请检查 CefSharp x86 运行库；ArcMap 仍可继续使用。";
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "LinkAgent.log"),
                        DateTime.Now.ToString("s") + " CefSharp: " + ex + Environment.NewLine);
                }
                catch { }
            }
        }

        private void InitializeBrowser()
        {
            lock (CefLock)
            {
                if (!_cefInitialized && !Cef.IsInitialized)
                {
                    var settings = new CefSettings();
                    settings.LogSeverity = LogSeverity.Disable;
                    // Keep Chromium compositing enabled. CefSharp.Wpf renders through
                    // the WPF compositor; disabling GPU/compositing produces a blank page.
                    // Only the sandbox switch is needed for the ArcMap host process.
                    // CefSharp versions can pre-populate this dictionary when the
                    // host has initialized Chromium before the Agent. Remove first
                    // so repeated/host initialization cannot throw a duplicate-key
                    // exception and silently leave the window empty.
                    settings.CefCommandLineArgs.Remove("no-sandbox");
                    settings.CefCommandLineArgs.Add("no-sandbox", "1");
                    var subprocess = Path.Combine(Path.GetDirectoryName(typeof(LinkAgentWindow).Assembly.Location), "CefSharp.BrowserSubprocess.exe");
                    if (File.Exists(subprocess)) settings.BrowserSubprocessPath = subprocess;
                    if (!Cef.Initialize(settings, false, (IApp)null)) throw new InvalidOperationException("CefSharp initialization returned false.");
                    _cefInitialized = true;
                }
            }
            var buildStamp = File.GetLastWriteTimeUtc(typeof(LinkAgentWindow).Assembly.Location).Ticks.ToString();
            _browser = new ChromiumWebBrowser(_server.BaseUrl + "index.html?v=" + buildStamp);
            _browser.ConsoleMessage += OnBrowserConsoleMessage;
            _browser.LoadError += OnBrowserLoadError;
            _browser.LoadingStateChanged += OnBrowserLoadingStateChanged;
            Panel.SetZIndex(_browser, 0);
            Panel.SetZIndex(LoadingText, 1);
            LoadingText.IsHitTestVisible = false;
            HostGrid.Children.Add(_browser);
        }

        private void OnBrowserLoadingStateChanged(object sender, LoadingStateChangedEventArgs e)
        {
            if (e.IsLoading || _closed || Dispatcher.HasShutdownStarted) return;
            try { Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closed || _pageLoadFailed) return;
                // A completed HTTP load does not mean React rendered. Verify the
                // visible chat shell before reporting a connected UI.
                if (_readinessTimer == null)
                {
                    _readinessDeadline = DateTime.UtcNow.AddSeconds(60);
                    _readinessTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
                    _readinessTimer.Tick += PollBrowserReady;
                    _readinessTimer.Start();
                    PollBrowserReady(this, EventArgs.Empty);
                }
            }), DispatcherPriority.Normal); }
            catch (InvalidOperationException) { /* The window dispatcher closed during navigation. */ }
        }

        private async void PollBrowserReady(object sender, EventArgs e)
        {
            if (_closed || _pageLoadFailed || _browser == null || _readinessPending) return;
            if (DateTime.UtcNow >= _readinessDeadline)
            {
                StopReadinessPoll();
                LoadingText.Visibility = Visibility.Visible;
                LoadingText.Text = "Agent 页面未能完成渲染。请查看 LinkAgent.log。";
                StatusText.Text = "Page unavailable";
                return;
            }
            _readinessPending = true;
            try
            {
                var check = await _browser.EvaluateScriptAsync("(function(){var shell=document.querySelector('.chat-shell'), main=document.querySelector('.chat-main'), input=document.querySelector('.composer .input'); return !!(shell&&main&&input&&shell.getBoundingClientRect().width>0&&shell.getBoundingClientRect().height>0);})()");
                if (_closed || _pageLoadFailed) return;
                if (check != null && check.Success && check.Result is bool && (bool)check.Result)
                {
                    StopReadinessPoll();
                    if (string.IsNullOrEmpty(_settingsWarning))
                    {
                        LoadingText.Visibility = Visibility.Collapsed;
                        StatusText.Text = "Connected";
                    }
                    else
                    {
                        LoadingText.Visibility = Visibility.Visible;
                        LoadingText.Text = _settingsWarning;
                        StatusText.Text = "Local mode";
                    }
                }
            }
            catch (Exception error)
            {
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "LinkAgent.log"), DateTime.Now.ToString("s") + " DOM readiness: " + error.Message + Environment.NewLine); } catch { }
            }
            finally { _readinessPending = false; }
        }

        private void StopReadinessPoll()
        {
            if (_readinessTimer == null) return;
            _readinessTimer.Stop();
            _readinessTimer.Tick -= PollBrowserReady;
            _readinessTimer = null;
        }

        private static void OnBrowserConsoleMessage(object sender, ConsoleMessageEventArgs e)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "LinkAgent.log"), DateTime.Now.ToString("s") + " JS " + e.Level + ": " + e.Message + " (" + e.Source + ":" + e.Line + ")" + Environment.NewLine); } catch { }
        }

        private void OnBrowserLoadError(object sender, LoadErrorEventArgs e)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "LinkAgent.log"), DateTime.Now.ToString("s") + " LOAD " + e.ErrorCode + ": " + e.ErrorText + " " + e.FailedUrl + Environment.NewLine); } catch { }
            if (string.Equals(Convert.ToString(e.ErrorCode), "Aborted", StringComparison.OrdinalIgnoreCase)) return;
            Uri failed;
            if (!Uri.TryCreate(e.FailedUrl, UriKind.Absolute, out failed) ||
                !e.FailedUrl.StartsWith(_server.BaseUrl, StringComparison.OrdinalIgnoreCase) ||
                !(failed.AbsolutePath == "/index.html" || failed.AbsolutePath.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))) return;
            if (_closed || Dispatcher.HasShutdownStarted) return;
            try { Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closed) return;
                _pageLoadFailed = true;
                StopReadinessPoll();
                LoadingText.Visibility = Visibility.Visible;
                LoadingText.Text = "Agent 页面加载失败：" + e.ErrorText;
                StatusText.Text = "Page unavailable";
            }), DispatcherPriority.Normal); }
            catch (InvalidOperationException) { /* The window dispatcher closed during navigation. */ }
        }

        private void OnClosed(object sender, EventArgs e)
        {
            Dispose();
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            StopReadinessPoll();
            Loaded -= OnLoaded;
            Closed -= OnClosed;
            try
            {
                if (_browser != null)
                {
                    _browser.ConsoleMessage -= OnBrowserConsoleMessage;
                    _browser.LoadError -= OnBrowserLoadError;
                    _browser.LoadingStateChanged -= OnBrowserLoadingStateChanged;
                    // CefSharp 75 must receive an explicit browser close before
                    // its managed wrapper is disposed. Disposing the wrapper
                    // directly while the renderer callback is still active can
                    // terminate ArcMap during Agent window shutdown.
                    try
                    {
                        if (_browser.IsBrowserInitialized) _browser.GetBrowser().CloseBrowser(true);
                    }
                    catch { }
                    _browser.Dispose();
                    _browser = null;
                }
            }
            finally { if (_server != null) _server.Dispose(); }
        }
    }
}


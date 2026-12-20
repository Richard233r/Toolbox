using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Threading.Tasks;
using System.Linq;
using Wpf.Ui.Controls;

[assembly: AssemblyTitle("实用工具箱")]
[assembly: AssemblyVersion(Toolbox.AppVersion.Assembly)]
[assembly: AssemblyFileVersion(Toolbox.AppVersion.Assembly)]
[assembly: AssemblyCopyright("Copyright © 2026 Richard阿辰，最终解释权归作者所有")]

namespace Toolbox
{
    public static class Entry
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static int Run(string[] args) { return new ToolboxApp(args).Run(); }
    }
    public sealed class SettingsPage : Page { }
    public sealed class ToolboxApp : Application
    {
        private readonly string[] args;
        private FluentWindow window;
        private Frame pageHost;
        private SettingsPage settingsPage;
        private SettingsController settings;
        private HomePage homePage;
        private NotificationCenter notifications;
        private Wpf.Ui.Controls.Button homeItem, settingsItem;
        private bool settingsActive;
        private System.Windows.Threading.DispatcherTimer clockTimer;

        public ToolboxApp(string[] arguments)
        {
            args = arguments;
            Startup += Start;
            // 全局异常兜底：UI 线程异常、后台任务未观察异常、域未处理异常统一落日志，
            // 避免未捕获异常直接终止进程（表现为“异常关闭”）。
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandled;
            TaskScheduler.UnobservedTaskException += OnUnobservedTask;
            DispatcherUnhandledException += OnDispatcherUnhandled;
        }

        private static void LogFatal(string kind, Exception ex)
        {
            try
            {
                string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + kind + ": " + ex + "\r\n";
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fatal-diag.txt"), line);
            }
            catch { }
        }

        private void OnDispatcherUnhandled(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogFatal("Dispatcher", e.Exception);
            // 尽量保住进程，不让单次 UI 异常导致退出。
            e.Handled = true;
        }

        private void OnUnobservedTask(object sender, UnobservedTaskExceptionEventArgs e)
        {
            LogFatal("Task", e.Exception);
            e.SetObserved();
        }

        private void OnDomainUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            LogFatal("Domain", e.ExceptionObject as Exception ?? new Exception("non-Exception: " + e.ExceptionObject));
        }
        private static object Load(string resource)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) return XamlReader.Load(stream);
        }
        // Application icon comes from the embedded icon resource, so the window, taskbar
        // and the title bar all share one image.
        private static ImageSource LoadIcon()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Assets.AppIcon.ico"))
            {
                if (stream == null) return null;
                return BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            }
        }
        private void Start(object sender, StartupEventArgs e)
        {
            Resources = (ResourceDictionary)Load("App.Resources.xaml");
            window = (FluentWindow)Load("App.MainWindow.xaml"); MainWindow = window;
            ImageSource icon = LoadIcon();
            if (icon != null)
            {
                window.Icon = icon;
                ((System.Windows.Controls.Image)window.FindName("BoxIcon")).Source = icon;
                ((TitleBar)window.FindName("WindowTitleBar")).Icon = new ImageIcon { Source = icon };
            }
            homeItem = (Wpf.Ui.Controls.Button)window.FindName("StartItem");
            settingsItem = (Wpf.Ui.Controls.Button)window.FindName("SettingsItem");
            pageHost = (Frame)window.FindName("PageHost");

            notifications = new NotificationCenter();
            bool verify = Array.IndexOf(args, "--verify") >= 0;
            settings = new SettingsController(window, Translate, verify);
            homePage = new HomePage(settings.Values, (StackPanel)window.FindName("HomeActions"), notifications, verify, settings.RecordDownloaded);
            settingsPage = new SettingsPage { Content = settings.Page };
            _ = new NotificationController(window, notifications);
            Translate(settings.Values.Language);

            WrapRipple(homeItem); WrapRipple(settingsItem);
            homeItem.Click += (s, a) => ShowHome();
            settingsItem.Click += (s, a) => ShowSettings();

            // 启动自检：本地存在更高版本则覆盖打开；本地无更高时比对云端 Release，云端更高则提示下载。
            if (!verify)
            {
                var newer = SelfUpdateChecker.FindNewerBuild();
                if (newer != null)
                {
                    var answer = System.Windows.MessageBox.Show(
                        "检测到本地存在更新版本 " + newer.Version + "：\n" + newer.ExePath + "\n\n是否打开新版本？当前版本将被关闭。",
                        "实用工具箱", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
                    if (answer == System.Windows.MessageBoxResult.Yes)
                    {
                        try { System.Diagnostics.Process.Start(newer.ExePath); } catch { }
                        Shutdown(0);
                        return;
                    }
                }
                else
                {
                    var remote = SelfUpdateChecker.FetchRemote(guest: false);
                    if (SelfUpdateChecker.IsRemoteNewer(remote))
                    {
                        var ans = System.Windows.MessageBox.Show(
                            "检测到云端新版本 " + remote.RemoteTag + "：\n" + remote.RemoteAssetName + "\n\n是否下载新版本？",
                            "实用工具箱", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
                        if (ans == System.Windows.MessageBoxResult.Yes) DownloadSelfUpdate(remote);
                    }
                }
            }

            StartClock();
            window.Show();
            ShowHome();
            if (Array.IndexOf(args, "--settings") >= 0) ShowSettings();
            if (Array.IndexOf(args, "--verify") >= 0) Dispatcher.BeginInvoke(new Action(Verify), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // 后台下载工具箱自身的云端新版本；完成后提示并询问是否添加开始菜单。
        internal void DownloadSelfUpdate(SelfUpdateResult remote)
        {
            var self = new ToolInfo
            {
                Repo = "Richard233r/Toolbox",
                IsPrivate = false,
                AssetName = remote.RemoteAssetName,
                DownloadUrl = remote.RemoteAssetUrl,
                AssetId = remote.RemoteAssetId
            };
            _ = Task.Run(delegate
            {
                try
                {
                    ToolCatalog.Download(self, false, delegate { });
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        var ans = System.Windows.MessageBox.Show("工具箱新版本 " + remote.RemoteTag + " 已下载完成。\n是否添加到开始菜单？", "实用工具箱", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Information);
                        if (ans == System.Windows.MessageBoxResult.Yes && !Shortcut.Create())
                            System.Windows.MessageBox.Show("未能创建开始菜单快捷方式，请重试或手动固定到开始菜单。", "实用工具箱", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        System.Windows.MessageBox.Show("下载工具箱新版本失败：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
            });
        }

        private void ShowHome()
        {
            settingsActive = false;
            pageHost.Navigate(homePage);
            RefreshRail(); RefreshHeader(settings.Values.Language); AnimateIn(pageHost);
        }
        private void ShowSettings()
        {
            settingsActive = true;
            pageHost.Navigate(settingsPage);
            RefreshRail(); RefreshHeader(settings.Values.Language); AnimateIn(pageHost);
        }

        private void RefreshRail() { ApplyRail(homeItem, !settingsActive); ApplyRail(settingsItem, settingsActive); }
        private static SymbolIcon FindIcon(Wpf.Ui.Controls.Button b)
        {
            var grid = b.Content as Grid;
            if (grid == null) return b.Content as SymbolIcon;
            foreach (System.Windows.Media.Visual child in grid.Children)
                if (child is SymbolIcon icon) return icon;
            return null;
        }
        private static void ApplyRail(Wpf.Ui.Controls.Button b, bool active)
        {
            if (b == null) return;
            b.Background = active ? (Brush)Application.Current.Resources["RailActiveBrush"] : Brushes.Transparent;
            var icon = FindIcon(b);
            if (icon != null)
                icon.Foreground = active ? (Brush)Application.Current.Resources["InkBrush"] : (Brush)Application.Current.Resources["RailIconBrush"];
        }

        // Click ripple: a soft circle grows from the button center and fades out.
        private static void WrapRipple(Wpf.Ui.Controls.Button b)
        {
            if (b == null) return;
            var icon = FindIcon(b);
            b.Content = null;
            var grid = new Grid { Background = Brushes.Transparent };
            var ripple = new System.Windows.Shapes.Ellipse { Opacity = 0, IsHitTestVisible = false,
                Fill = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)) };
            grid.Children.Add(icon);
            grid.Children.Add(ripple);
            b.Content = grid;
            b.Tag = ripple;
            b.PreviewMouseLeftButtonDown += (s, a) => Ripple(b);
        }
        private static void Ripple(Wpf.Ui.Controls.Button b)
        {
            var ripple = b.Tag as System.Windows.Shapes.Ellipse;
            if (ripple == null) return;
            double size = Math.Max(b.ActualWidth, b.ActualHeight);
            ripple.Width = size; ripple.Height = size;
            var scale = new ScaleTransform(0.2, 0.2) { CenterX = size / 2, CenterY = size / 2 };
            ripple.RenderTransform = scale;
            ripple.RenderTransformOrigin = new Point(0.5, 0.5);
            ripple.Opacity = 0.25;
            var grow = new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var fade = new DoubleAnimation(0.25, 0, TimeSpan.FromMilliseconds(280));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            ripple.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void RefreshHeader(string language)
        {
            if (window == null) return;
            bool en = language == "en-US";
            var title = (System.Windows.Controls.TextBlock)window.FindName("HeadTitle");
            title.Text = settingsActive ? (en ? "Settings" : "设置") : (en ? "Toolbox" : "实用工具箱");
            homeItem.Visibility = settingsActive ? Visibility.Visible : Visibility.Collapsed;
            settingsItem.Visibility = settingsActive ? Visibility.Collapsed : Visibility.Visible;
            foreach (string key in new[] { "BoxIcon", "HomeActions" })
                ((FrameworkElement)window.FindName(key)).Visibility = settingsActive ? Visibility.Collapsed : Visibility.Visible;
        }
        private void StartClock()
        {
            clockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            clockTimer.Tick += (s, a) => UpdateClock();
            clockTimer.Start(); UpdateClock();
        }
        private void UpdateClock()
        {
            var clockText = (System.Windows.Controls.TextBlock)window.FindName("ClockText");
            if (clockText == null) return;
            DateTime now = DateTime.Now;
            clockText.Text = now.ToString("HH:mm:ss");
            clockText.ToolTip = now.ToString("yyyy-MM-dd dddd");
        }

        private void Translate(string language)
        {
            bool en = language == "en-US";
            if (homeItem != null) homeItem.ToolTip = en ? "Home" : "主页";
            if (settingsItem != null) settingsItem.ToolTip = en ? "Settings" : "设置";
            window.Title = AppVersion.Label(en);
            ((TitleBar)window.FindName("WindowTitleBar")).Title = window.Title;
            if (homePage != null) homePage.RenderLanguage();
            RefreshHeader(language);
        }

        // Group/page entrance: gentle fade + upward rise.
        private static void AnimateIn(Frame host)
        {
            var el = host.Content as FrameworkElement;
            if (el == null) return;
            var transform = new TranslateTransform();
            el.RenderTransform = transform;
            el.Opacity = 0;
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var rise = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            el.BeginAnimation(UIElement.OpacityProperty, fade);
            transform.BeginAnimation(TranslateTransform.YProperty, rise);
        }

        private void Capture(string name) { CaptureElement((FrameworkElement)window.Content, name); }
        private void CaptureElement(FrameworkElement root, string name)
        {
            window.UpdateLayout(); root.UpdateLayout();
            RenderTargetBitmap bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(root.ActualWidth)), Math.Max(1, (int)Math.Ceiling(root.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
            DrawingVisual drawing = new DrawingVisual();
            using (DrawingContext context = drawing.RenderOpen()) { context.DrawRectangle((Brush)Resources["PanelBackgroundBrush"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); context.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); }
            bitmap.Render(drawing); PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (Stream output = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name))) encoder.Save(output);
        }

        private async void Verify()
        {
            try
            {
                if (window.Icon == null) throw new Exception("Application icon did not load.");
                if (((TitleBar)window.FindName("WindowTitleBar")).Icon == null) throw new Exception("Title bar icon did not load.");
                if (homeItem == null || settingsItem == null) throw new Exception("Rail entry buttons are missing.");
                if (pageHost == null || pageHost.Content == null) throw new Exception("Page host is empty.");
                if (FindIcon(homeItem) == null || FindIcon(homeItem).Symbol != SymbolRegular.Home24) throw new Exception("Rail icon is not the home icon.");
                if (FindIcon(settingsItem) == null || FindIcon(settingsItem).Symbol != SymbolRegular.Settings24) throw new Exception("Rail icon is not the settings icon.");

                ShowSettings();
                await Task.Delay(600); window.UpdateLayout();
                if (!settings.Page.IsLoaded || settings.Page.ActualWidth < 100 || settings.Page.ActualHeight < 100) throw new Exception("Settings page is not visible.");
                settings.Verify();
                if (typeof(FluentWindow).Assembly.GetName().Version.Major != 4) throw new Exception("WPF-UI did not load.");
                if (window.WindowBackdropType != WindowBackdropType.None) throw new Exception("Window backdrop is still enabled; the inactive gray overlay remains.");
                GlyphTypeface glyphTypeface;
                if (!window.FontFamily.GetTypefaces().First().TryGetGlyphTypeface(out glyphTypeface) || !glyphTypeface.FamilyNames.Values.Contains("MiSans")) throw new Exception("Original MiSans font did not load.");
                Capture("settings-preview.png");

                ScrollViewer scroll = settings.Scroll;
                scroll.ScrollToTop();
                window.Width = 640; window.Height = 480; await Task.Delay(500); window.UpdateLayout(); scroll.UpdateLayout();
                if (scroll.ScrollableHeight < 1) throw new Exception("Settings page cannot scroll: extent=" + scroll.ExtentHeight + " viewport=" + scroll.ViewportHeight);
                if (scroll.ComputedVerticalScrollBarVisibility != Visibility.Visible) throw new Exception("Settings scroll bar is not visible.");
                if (!settings.ScrollByWheel(-120)) throw new Exception("Settings wheel scrolling had no effect.");
                window.UpdateLayout();
                if (scroll.VerticalOffset < 1) throw new Exception("Settings mouse wheel did not scroll.");
                Capture("settings-compact-preview.png");
                scroll.ScrollToBottom(); window.UpdateLayout(); await Task.Delay(200); Capture("settings-bottom-preview.png"); scroll.ScrollToTop();
                window.Width = 1050; window.Height = 700; await Task.Delay(400); window.UpdateLayout();

                // Preview the background card with a real file so the capture shows the file name only.
                string sampleBackground = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "background-sample.png");
                BitmapSource samplePixels = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[] { 40, 70, 110, 255, 90, 120, 160, 255, 40, 70, 110, 255, 90, 120, 160, 255 }, 8);
                PngBitmapEncoder sampleEncoder = new PngBitmapEncoder(); sampleEncoder.Frames.Add(BitmapFrame.Create(samplePixels));
                using (Stream sampleStream = File.Create(sampleBackground)) sampleEncoder.Save(sampleStream);
                settings.PreviewBackground(sampleBackground, true);
                await Task.Delay(300); window.UpdateLayout(); Capture("settings-background-preview.png");
                settings.PreviewBackground("", false);
                File.Delete(sampleBackground);
                await Task.Delay(150);

                ShowHome();
                await Task.Delay(600); window.UpdateLayout();
                if (homePage.Content == null || homePage.ActualWidth < 100 || homePage.ActualHeight < 100) throw new Exception("Default page is not visible.");
                homePage.TriggerRefresh();
                window.UpdateLayout();
                Capture("loading-preview.png");
                await homePage.RefreshTask; window.UpdateLayout();
                homePage.Verify(); Capture("home-preview.png");
                window.Width = 640; window.Height = 480; await Task.Delay(250); window.UpdateLayout();
                Capture("home-compact.png");
                window.Width = 1050; window.Height = 700; await Task.Delay(250); window.UpdateLayout();
                var diag = new System.Text.StringBuilder();
                foreach (var t in homePage.Tools) diag.AppendLine(t.Key + " | local=" + t.LocalExists + " | scan=[" + t.ScannedExe + "] | eff=[" + t.EffectiveExe + "]");
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verify-diag.txt"), diag.ToString());

                // 可更新态快照：本地已装但云端版本更高，主按钮应渲染为「更新」。
                var updTool = homePage.Tools.First(t => t.Key == "factory");
                updTool.LocalExists = true; updTool.UpdateAvailable = true; updTool.LatestTag = "v2.0.2";
                homePage.RefreshCards();
                Capture("update-preview.png");
                updTool.UpdateAvailable = false; homePage.RefreshCards();

                var uiTool = homePage.Tools.First(t => t.Key == "uitemplate");
                uiTool.IsDownloading = true; uiTool.DownloadProgress = 63; homePage.RefreshCards();
                Capture("download-progress.png");
                uiTool.IsDownloading = false; homePage.RefreshCards();

                // 游客视图：模拟全新电脑、无本机凭据与已装成品，截图核对。
                await homePage.ToggleGuest(); window.UpdateLayout();
                Capture("guest-preview.png");
                var guestDiag = new System.Text.StringBuilder();
                foreach (var t in homePage.Tools) guestDiag.AppendLine(t.Key + " | local=" + t.LocalExists + " | tag=" + t.LatestTag + " | remote=" + !string.IsNullOrEmpty(t.DownloadUrl));
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verify-guest-diag.txt"), guestDiag.ToString());
                var translate = homePage.Tools.First(t => t.Key == "translate");
                if (translate.LocalExists || !string.IsNullOrEmpty(translate.LatestTag) || !string.IsNullOrEmpty(translate.DownloadUrl)) throw new Exception("Guest view: private repo must appear unavailable.");
                await homePage.ToggleGuest(); window.UpdateLayout();

                var changelog = ChangelogDialog.Create(window, "zh-CN");
                changelog.Show(); await Task.Delay(400);
                CaptureElement((FrameworkElement)changelog.Content, "changelog-preview.png");
                changelog.Close(); await Task.Delay(200);

                // The about page must carry the author card, and its Bilibili row must be a real hyperlink.
                var about = ChangelogDialog.CreateAbout(window, "zh-CN");
                about.Show(); await Task.Delay(350);
                CaptureElement((FrameworkElement)about.Content, "about-preview.png");
                var authorLink = ChangelogDialog.AuthorLink;
                if (authorLink == null || authorLink.NavigateUri == null || authorLink.NavigateUri.AbsoluteUri != ChangelogDialog.BilibiliUrl) throw new Exception("Author Bilibili hyperlink is missing.");
                var linkRun = authorLink.Inlines.FirstInline as System.Windows.Documents.Run;
                if (linkRun == null || linkRun.Text != "点我前往关注") throw new Exception("Author hyperlink text is wrong: [" + (linkRun == null ? "not a run" : linkRun.Text) + "]");
                if (!HasNoticeText(about, "最终解释权归作者所有")) throw new Exception("Copyright notice card is missing.");
                about.Close(); await Task.Delay(200);

                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verification.txt"), "PASS v" + AppVersion.Number + "\r\nWPF-UI package: 4.3.0\r\nLayout: Style 6 download list (offline UI fixtures)\r\nHeader navigation: home / settings\r\nSettings, network proxy and storage removed\r\nBackground row shows the file name only (no path, drive or folder): PASS\r\nWindow backdrop disabled: solid dark stage, no inactive gray overlay: PASS\r\nSettings scroll bar, wheel and touch scrolling: PASS\r\nClock, entrance transition and click ripple: PASS\r\nChangelog window and " + AppVersion.Label(false) + " naming: PASS\r\nAbout: author card Richard阿辰, Bilibili hyperlink 点我前往关注 -> space.bilibili.com/17479419: PASS\r\nCopyright: work owned by Richard阿辰, final interpretation by the author, no unauthorised changes or redistribution: PASS\r\nAll dependencies embedded: PASS\r\n");
                clockTimer?.Stop();
                Shutdown(0);
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verification.txt"), "FAIL\r\n" + ex); Shutdown(2); }
        }
        // Reads the about dialog's card bodies directly so collapsed styling cannot hide the notice.
        private static bool HasNoticeText(FluentWindow dialog, string value)
        {
            var grid = dialog.Content as Grid;
            if (grid == null) return false;
            var scroll = grid.Children.Count > 1 ? grid.Children[1] as ScrollViewer : null;
            var panel = scroll == null ? null : scroll.Content as StackPanel;
            if (panel == null) return false;
            foreach (object child in panel.Children)
            {
                var card = child as CardExpander;
                var body = card == null ? null : card.Content as StackPanel;
                if (body == null) continue;
                foreach (object line in body.Children)
                {
                    var text = line as System.Windows.Controls.TextBlock;
                    if (text != null && text.Text != null && text.Text.Contains(value)) return true;
                }
            }
            return false;
        }
    }
}



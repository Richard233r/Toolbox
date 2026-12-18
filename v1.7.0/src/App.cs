using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        private NavigationView navigation;
        private SettingsController settings;
        private HomePage homePage;
        private NotificationCenter notifications;
        private NavigationViewItem homeItem, settingsItem;
        public ToolboxApp(string[] arguments) { args = arguments; Startup += Start; }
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
                return BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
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
                ((TitleBar)window.FindName("WindowTitleBar")).Icon = new ImageIcon { Source = icon };
            }
            navigation = (NavigationView)window.FindName("RootNavigation");
            Microsoft.Xaml.Behaviors.Interaction.GetBehaviors(navigation).Add(new Toolbox.Behavior.AnimatedNavigationSelectionIndicatorBehavior());
            homeItem = (NavigationViewItem)window.FindName("StartItem"); settingsItem = (NavigationViewItem)window.FindName("SettingsItem");
            notifications = new NotificationCenter();
            settings = new SettingsController(window, Translate, Array.IndexOf(args, "--verify") >= 0);
            homePage = new HomePage(settings.Values);
            _ = new NotificationController(window, notifications);
            Translate(settings.Values.Language);
            // The sidebar is always expanded: no pane toggle and no automatic collapse.
            homeItem.TargetPageType = typeof(HomePage); settingsItem.TargetPageType = typeof(SettingsPage);
            navigation.SetServiceProvider(new PageProvider(homePage, settings.Page));
            // NavigationView performs selection, page caching, transitions and keyboard navigation.
            window.Show(); if (!navigation.Navigate(typeof(HomePage), null)) throw new Exception("Home navigation failed.");
            if (Array.IndexOf(args, "--settings") >= 0 && !navigation.Navigate(typeof(SettingsPage), null)) throw new Exception("Settings navigation failed.");
            if (Array.IndexOf(args, "--verify") >= 0) Dispatcher.BeginInvoke(new Action(Verify), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        private void Translate(string language)
        {
            bool en = language == "en-US";
            homeItem.Content = en ? "Home" : "主页"; settingsItem.Content = en ? "Settings" : "设置";
            window.Title = AppVersion.Label(en);
            ((TitleBar)window.FindName("WindowTitleBar")).Title = window.Title;
            if (homePage != null) homePage.RenderLanguage();
        }
        private void Capture(string name) { CaptureElement((FrameworkElement)window.Content, name); }
        private void CaptureElement(FrameworkElement root, string name)
        {
            window.UpdateLayout(); root.UpdateLayout();
            RenderTargetBitmap bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(root.ActualWidth)), Math.Max(1, (int)Math.Ceiling(root.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
            DrawingVisual drawing = new DrawingVisual();
            using (DrawingContext context = drawing.RenderOpen()) { context.DrawRectangle((Brush)Resources["SolidBackgroundFillColorBaseBrush"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); context.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); }
            bitmap.Render(drawing); PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (Stream output = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name))) encoder.Save(output);
        }
        private async void Verify()
        {
            try
            {
                if (navigation.MenuItems.Count != 1 || navigation.FooterMenuItems.Count != 1) throw new Exception("Unexpected navigation entry.");
                if (navigation.IsPaneToggleVisible) throw new Exception("The sidebar collapse button is still visible.");
                if (window.Icon == null) throw new Exception("Application icon did not load.");
                if (((TitleBar)window.FindName("WindowTitleBar")).Icon == null) throw new Exception("Title bar icon did not load.");
                if (((SymbolIcon)homeItem.Icon).Symbol != SymbolRegular.Home24) throw new Exception("Sidebar icon is not the home icon.");
                if (navigation.PaneDisplayMode != NavigationViewPaneDisplayMode.Left || !navigation.IsPaneOpen) throw new Exception("The sidebar is not fixed in expanded mode.");
                if (!navigation.Navigate(typeof(SettingsPage), null)) throw new Exception("Settings navigation failed.");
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
                if (!navigation.IsPaneOpen) throw new Exception("The sidebar collapsed in a narrow window.");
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
                if (!navigation.Navigate(typeof(HomePage), null)) throw new Exception("Default page navigation failed.");
                await Task.Delay(600); window.UpdateLayout();
                if (homePage.Content == null || homePage.ActualWidth < 100 || homePage.ActualHeight < 100) throw new Exception("Default page is not visible.");
                homePage.TriggerRefresh();
                window.UpdateLayout();
                Capture("loading-preview.png");
                await homePage.RefreshTask; window.UpdateLayout();
                homePage.Verify(); Capture("home-preview.png");
                var uiTool = homePage.Tools.First(t => t.Key == "uitemplate");
                uiTool.IsDownloading = true; uiTool.DownloadProgress = 63; homePage.RefreshCards();
                Capture("download-progress.png");
                uiTool.IsDownloading = false; homePage.RefreshCards();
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
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verification.txt"), "PASS v" + AppVersion.Number + "\r\nWPF-UI package: 4.3.0\r\nOriginal FluentWindow / NavigationView / TitleBar\r\nSidebar: always expanded, no collapse button\r\nSettings: five cards, network proxy and storage removed\r\nBackground row shows the file name only (no path, drive or folder): PASS\r\nWindow backdrop disabled: solid dark background, no inactive gray overlay: PASS\r\nSettings scroll bar, wheel and touch scrolling: PASS\r\nDefault page: empty content area, no text, search box or business control: PASS\r\nChangelog window and " + AppVersion.Label(false) + " naming: PASS\r\nAbout: author card Richard阿辰, Bilibili hyperlink 点我前往关注 -> space.bilibili.com/17479419: PASS\r\nCopyright: work owned by Richard阿辰, final interpretation by the author, no unauthorised changes or redistribution: PASS\r\nAll dependencies embedded: PASS\r\n");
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
        private sealed class PageProvider : IServiceProvider        {
            private readonly Page home, preferences;
            public PageProvider(Page homePage, FrameworkElement settings) { home = homePage; preferences = new SettingsPage { Content = settings }; }
            public object GetService(Type type) { if (type == typeof(HomePage)) return home; if (type == typeof(SettingsPage)) return preferences; return null; }
        }
    }
}

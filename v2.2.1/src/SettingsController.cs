using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Xml.Linq;

namespace Toolbox
{
    public sealed class ToolboxSettings
    {
        public string Language = "zh-CN", ImagePath = "", Stretch = "UniformToFill";
        public bool BackgroundEnabled, ExitToTray;
        public double Opacity = 0.35;
        // 各工具本地 exe 的自定义路径；空串表示使用主页内置默认路径。
        public string TranslateExe = "", EnshroudedExe = "", FactoryExe = "", ItemsExe = "", UITemplateExe = "", SaveManagerExe = "", LdoeExe = "";
        // 工具 Key → 上次下载成品的本地路径；下载成功后写入，重启后据此优先识别已下载版本。
        public System.Collections.Generic.Dictionary<string, string> Downloaded = new System.Collections.Generic.Dictionary<string, string>();
        public static ToolboxSettings Load(string path)
        {
            ToolboxSettings s = new ToolboxSettings();
            if (!File.Exists(path)) return s;
            XElement e = XElement.Load(path);
            s.Language = (string)e.Element("Language") ?? s.Language;
            s.ImagePath = (string)e.Element("ImagePath") ?? "";
            s.Stretch = (string)e.Element("Stretch") ?? s.Stretch;
            s.BackgroundEnabled = (bool?)e.Element("BackgroundEnabled") ?? false;
            s.ExitToTray = (bool?)e.Element("ExitToTray") ?? false;
            s.Opacity = Math.Max(0, Math.Min(1, (double?)e.Element("Opacity") ?? 0.35));
            if (double.IsNaN(s.Opacity) || double.IsInfinity(s.Opacity)) s.Opacity = 0.35;
            s.TranslateExe = (string)e.Element("TranslateExe") ?? "";
            s.EnshroudedExe = (string)e.Element("EnshroudedExe") ?? "";
            s.FactoryExe = (string)e.Element("FactoryExe") ?? "";
            s.ItemsExe = (string)e.Element("ItemsExe") ?? "";
            s.UITemplateExe = (string)e.Element("UITemplateExe") ?? "";
            s.SaveManagerExe = (string)e.Element("SaveManagerExe") ?? "";
            s.LdoeExe = (string)e.Element("LdoeExe") ?? "";
            var dl = e.Element("Downloaded");
            if (dl != null)
            {
                foreach (var el in dl.Elements())
                {
                    string v = (string)el;
                    if (!string.IsNullOrWhiteSpace(v)) s.Downloaded[el.Name.LocalName] = v;
                }
            }
            if (s.Language != "zh-CN" && s.Language != "en-US") s.Language = "zh-CN";
            return s;
        }
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            XElement e = new XElement("Settings",
                new XElement("Language", Language), new XElement("ImagePath", ImagePath), new XElement("Stretch", Stretch),
                new XElement("BackgroundEnabled", BackgroundEnabled), new XElement("ExitToTray", ExitToTray), new XElement("Opacity", Opacity),
                new XElement("TranslateExe", TranslateExe), new XElement("EnshroudedExe", EnshroudedExe), new XElement("FactoryExe", FactoryExe), new XElement("ItemsExe", ItemsExe), new XElement("UITemplateExe", UITemplateExe), new XElement("SaveManagerExe", SaveManagerExe), new XElement("LdoeExe", LdoeExe),
                new XElement("Downloaded", Downloaded.Select(kv => new XElement(kv.Key, kv.Value))));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { e.Save(temporary); if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    public sealed partial class SettingsController : IDisposable
    {
        private readonly Window window;
        private readonly ToolboxSettings settings;
        private readonly string configPath;
        private readonly Action<string> translateNavigation;
        private readonly StackPanel content;
        private readonly ScrollViewer scroll;
        private readonly FrameworkElement navigationViewport;
        private readonly Image background;
        private System.Windows.Forms.NotifyIcon tray;
        private bool reallyExit, loading;
        private string imageError = "";
        public FrameworkElement Page { get; private set; }
        public ScrollViewer Scroll { get { return scroll; } }
        public int SectionCount { get; private set; }
        public ToolboxSettings Values { get { return settings; } }
        public string ConfigDirectory { get { return Path.GetDirectoryName(configPath); } }
        public SettingsController(Window target, Action<string> translate, bool verification)
        {
            window = target; translateNavigation = translate;
            configPath = Path.Combine(verification ? Path.Combine(Path.GetTempPath(), "Toolbox-verify-" + Guid.NewGuid().ToString("N")) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Toolbox"), "settings.xml");
            try { settings = ToolboxSettings.Load(configPath); } catch { settings = new ToolboxSettings(); }
            background = (Image)window.FindName("BackgroundImage");
            using (Stream stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("App.Pages.CommonSettingsPage.xaml")) Page = (FrameworkElement)System.Windows.Markup.XamlReader.Load(stream);
            scroll = (ScrollViewer)Page;
            content = (StackPanel)Page.FindName("SettingsContent");
            navigationViewport = (FrameworkElement)window.FindName("PageHost");
            navigationViewport.SizeChanged += delegate { ResizeScrollViewport(); };
            window.Loaded += delegate { ResizeScrollViewport(); };
            // Wheel events inside cards and expanders bubble up; scroll the page itself so the
            // scroll bar thumb and the wheel both work over the whole settings surface.
            scroll.PreviewMouseWheel += delegate (object sender, MouseWheelEventArgs e)
            {
                if (ScrollByWheel(e.Delta)) e.Handled = true;
            };
            ApplyBackground(); Render(); translateNavigation(settings.Language);
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!reallyExit && settings.ExitToTray)
                {
                    try { EnsureTray(); window.Hide(); e.Cancel = true; } catch { e.Cancel = false; }
                }
            };
            window.Closed += delegate { Dispose(); };
        }
        private string L(string zh, string en) { return settings.Language == "en-US" ? en : zh; }
        private void ResizeScrollViewport()
        {
            if (navigationViewport.ActualHeight > 1) scroll.MaxHeight = navigationViewport.ActualHeight;
        }
        // Shared by the wheel handler and the verification run.
        internal bool ScrollByWheel(int delta)
        {
            if (scroll.ScrollableHeight <= 0) return false;
            double targetOffset = Math.Max(0, Math.Min(scroll.ScrollableHeight, scroll.VerticalOffset - delta));
            if (Math.Abs(targetOffset - scroll.VerticalOffset) <= 0.1) return false;
            scroll.ScrollToVerticalOffset(targetOffset);
            return true;
        }
        private void Save()
        {
            try { settings.Save(configPath); }
            catch (Exception ex) { MessageBox.Show(window, L("无法保存设置：", "Cannot save settings: ") + ex.Message, L("设置", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        // 记录某次下载成功的成品路径并落盘；重启后据此优先识别已下载版本，避免重复提示更新或重复下载。
        public void RecordDownloaded(ToolInfo tool)
        {
            if (string.IsNullOrWhiteSpace(tool.LocalExePath) || !File.Exists(tool.LocalExePath)) return;
            settings.Downloaded[tool.Key] = tool.LocalExePath;
            try { settings.Save(configPath); } catch { }
        }
        private void Heading(string title)
        {
            TextBlock heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 18, Margin = new Thickness(0, 0, 0, 12) };
            heading.Foreground = (Brush)Application.Current.Resources["InkBrush"];
            content.Children.Add(heading);
        }
        private ComboBox Combo(string[] names, string[] values, string selected, Action<string> changed)
        {
            ComboBox box = new ComboBox { MinWidth = 180, MaxWidth = 280, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 5, 8, 5) };
            for (int i = 0; i < names.Length; i++) { ComboBoxItem item = new ComboBoxItem { Content = names[i], Tag = values[i] }; box.Items.Add(item); if (selected == values[i]) box.SelectedItem = item; }
            if (box.SelectedItem == null) box.SelectedIndex = 0;
            box.SelectionChanged += delegate { if (!loading) changed((string)((ComboBoxItem)box.SelectedItem).Tag); }; return box;
        }
        private void ApplyBackground()
        {
            imageError = ""; background.Source = null;
            if (!string.IsNullOrEmpty(settings.ImagePath))
            {
                try
                {
                    BitmapImage bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    using (FileStream stream = File.OpenRead(settings.ImagePath)) { bitmap.StreamSource = stream; bitmap.EndInit(); }
                    bitmap.Freeze(); background.Source = bitmap;
                }
                catch (Exception ex) { imageError = ex.Message; }
            }
            Stretch mode; background.Stretch = Enum.TryParse<Stretch>(settings.Stretch, out mode) ? mode : Stretch.UniformToFill;
            background.Opacity = settings.Opacity;
            bool enabled = settings.BackgroundEnabled && background.Source != null;
            background.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        }
        private void EnsureTray()
        {
            if (tray != null) return;
            tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = L("实用工具箱", "Toolbox"), Visible = true };
            System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add(L("打开", "Open"), null, delegate { ShowWindow(); });
            menu.Items.Add(L("退出", "Exit"), null, delegate { reallyExit = true; window.Close(); });
            tray.ContextMenuStrip = menu; tray.DoubleClick += delegate { ShowWindow(); };
        }
        private void ShowWindow() { window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }
        // Verification helper: show a background file without touching the saved settings.
        internal void PreviewBackground(string path, bool enabled)
        {
            settings.ImagePath = path ?? "";
            settings.BackgroundEnabled = enabled;
            ApplyBackground();
            Render();
        }

        public void Dispose() { if (tray != null) { tray.Visible = false; if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose(); tray.Dispose(); tray = null; } }
        // Reads the non-editable background name label straight from the settings page object graph.
        private static System.Windows.Controls.TextBlock FindImageNameBox(StackPanel panel)
        {
            foreach (object child in panel.Children)
            {
                var expander = child as Wpf.Ui.Controls.CardExpander;
                var body = expander == null ? null : expander.Content as StackPanel;
                if (body == null) continue;
                foreach (object line in body.Children)
                {
                    var label = line as System.Windows.Controls.TextBlock;
                    if (label != null && (string)label.Tag == "BackgroundImageName") return label;
                }
            }
            return null;
        }
        public void Verify()
        {
            if (SectionCount != 8) throw new Exception("Expected eight application settings cards.");
            if (ShortImageName("C:\\folder\\wallpaper.png") != "wallpaper.png") throw new Exception("Background image shows a full path.");
            if (ShortImageName("") != "" || ShortImageName(null) != "") throw new Exception("Empty background path is not handled.");
            string testPath = Path.Combine(ConfigDirectory, "roundtrip.xml");
            ToolboxSettings sample = new ToolboxSettings { Language = "en-US", Opacity = 0.73, BackgroundEnabled = true, ExitToTray = true, Stretch = "Uniform", ImagePath = "C:\\example.png", TranslateExe = "C:\\t.exe", EnshroudedExe = "C:\\e.exe", FactoryExe = "C:\\f.exe", ItemsExe = "C:\\i.exe", UITemplateExe = "C:\\u.exe", SaveManagerExe = "C:\\s.exe", LdoeExe = "C:\\l.exe", Downloaded = new System.Collections.Generic.Dictionary<string,string> { { "translate", "C:\\d.exe" } } };
            try
            {
                sample.Save(testPath); ToolboxSettings restored = ToolboxSettings.Load(testPath);
                if (restored.Language != sample.Language || restored.Opacity != sample.Opacity || !restored.ExitToTray || restored.ImagePath != sample.ImagePath || restored.Stretch != sample.Stretch || !restored.BackgroundEnabled || restored.TranslateExe != sample.TranslateExe || restored.EnshroudedExe != sample.EnshroudedExe || restored.FactoryExe != sample.FactoryExe || restored.ItemsExe != sample.ItemsExe || restored.UITemplateExe != sample.UITemplateExe || restored.SaveManagerExe != sample.SaveManagerExe || restored.LdoeExe != sample.LdoeExe || restored.Downloaded["translate"] != sample.Downloaded["translate"]) throw new Exception("Settings round-trip failed.");
                settings.Language = "en-US"; translateNavigation(settings.Language); Render();
                if (((TextBlock)content.Children[0]).Text != "Software settings") throw new Exception("English UI did not apply.");
                settings.Language = "zh-CN"; translateNavigation(settings.Language); Render();
                byte[] pixels = new byte[] { 20, 90, 180, 255 };
                BitmapSource source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixels, 4);
                PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source));
                string imagePath = Path.Combine(ConfigDirectory, "test-background.png");
                using (Stream output = File.Create(imagePath)) encoder.Save(output);
                settings.ImagePath = imagePath; settings.BackgroundEnabled = true; settings.Opacity = 0.73;
                ApplyBackground();
                if (background.Source == null || background.Visibility != Visibility.Visible || background.Opacity != 0.73) throw new Exception("Background settings did not apply.");
                File.Delete(imagePath); // OnLoad must release the original file.
                settings.ImagePath = ""; settings.BackgroundEnabled = false; settings.Opacity = 0.35; ApplyBackground();
                // A deep path must still render as a bare file name, never as a folder or drive.
                settings.ImagePath = "C:\\Users\\name\\Pictures\\壁纸 4K.png"; ApplyBackground(); Render();
                var nameBox = FindImageNameBox(content);
                if (nameBox == null) throw new Exception("The background image row is missing.");
                if (nameBox.Text != "壁纸 4K.png" || nameBox.Text.IndexOf('\\') >= 0 || nameBox.Text.IndexOf('/') >= 0 || nameBox.Text.IndexOf(':') >= 0) throw new Exception("The background row still shows a path: " + nameBox.Text);
                settings.ImagePath = ""; ApplyBackground(); Render();
                EnsureTray();
                if (tray == null || !tray.Visible || tray.ContextMenuStrip.Items.Count != 2) throw new Exception("Tray initialization failed.");
                Dispose();
            }
            finally { if (File.Exists(testPath)) File.Delete(testPath); if (Directory.Exists(ConfigDirectory)) Directory.Delete(ConfigDirectory, false); }
        }
    }
}

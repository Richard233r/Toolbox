using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Wpf.Ui.Controls;
using MessageBox = System.Windows.MessageBox;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Toolbox
{
    // Settings cards built from Fluent cards, expanders, toggles and buttons.
    // Network proxy and storage sections are intentionally absent from this build.
    public sealed partial class SettingsController
    {
        // The settings page only ever shows the file name of the chosen background: no folder,
        // no drive, no long path, whatever the saved value looks like.
        internal static string ShortImageName(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string trimmed = path.Trim().Trim('"').Trim(' ', '\t');
            while (trimmed.EndsWith("\\") || trimmed.EndsWith("/")) trimmed = trimmed.Substring(0, trimmed.Length - 1);
            string name = Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(name))
            {
                string[] segments = trimmed.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
                name = segments.Length > 0 ? segments[segments.Length - 1] : "";
            }
            return name;
        }

        private System.Windows.Controls.TextBlock Text(string value, bool secondary)
        {
            var text = new System.Windows.Controls.TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            text.Foreground = (Brush)Application.Current.Resources[secondary ? "Ink3Brush" : "InkBrush"];
            if (secondary) { text.FontSize = 12; text.Margin = new Thickness(0, 4, 0, 0); }
            return text;
        }
        private StackPanel Header(string title, string description)
        {
            StackPanel header = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(Text(title, false)); header.Children.Add(Text(description, true)); return header;
        }
        private void OriginalCard(string title, string description, UIElement control, SymbolRegular symbol)
        {
            SectionCount++;
            FrameworkElement element = control as FrameworkElement;
            if (element != null) element.Margin = new Thickness(16, 0, 36, 0);
            content.Children.Add(new CardControl { Margin = new Thickness(0, 0, 0, 12), Header = Header(title, description), Icon = new SymbolIcon(symbol), Content = control });
        }
        private ToggleButton Switch(bool value, Action<bool> changed)
        {
            var toggle = new ToggleButton { Style = (Style)Application.Current.Resources["GlassSwitch"], IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
            toggle.Checked += delegate { if (!loading) changed(true); };
            toggle.Unchecked += delegate { if (!loading) changed(false); }; return toggle;
        }
        private Grid Row(string title, string description, UIElement control)
        {
            Grid row = new Grid { Margin = new Thickness(16) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Header(title, description)); Grid.SetColumn(control, 1);
            FrameworkElement e = control as FrameworkElement; if (e != null) { e.Margin = new Thickness(16, 0, 24, 0); e.VerticalAlignment = VerticalAlignment.Center; }
            row.Children.Add(control); return row;
        }
        private System.Windows.Controls.Button FluentButton(string title, Action action)
        {
            var button = new Wpf.Ui.Controls.Button { Content = title, VerticalAlignment = VerticalAlignment.Center };
            button.Click += delegate { action(); }; return button;
        }
        // 单个工具的本地程序路径：浏览选择 exe 或清除覆盖，留空时回落到默认路径。
        private void ToolLocationRow(StackPanel body, string title, Func<string> get, Action<string> set)
        {
            string current = get();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var browse = FluentButton(L("浏览", "Browse"), delegate
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "可执行程序|*.exe" };
                if (dialog.ShowDialog(window) == true) { set(dialog.FileName); Save(); Render(); }
            });
            var clear = FluentButton(L("清除", "Clear"), delegate { set(""); Save(); Render(); });
            clear.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(browse); buttons.Children.Add(clear);

            var row = new Grid { Margin = new Thickness(16) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Header(title, L("本地程序路径", "Local executable")));
            Grid.SetColumn(buttons, 1);
            buttons.Margin = new Thickness(16, 0, 24, 0);
            row.Children.Add(buttons);
            body.Children.Add(row);

            var pathText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(current) ? L("使用默认路径", "Default path") : ShortImageName(current),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16, 0, 36, 12)
            };
            pathText.Foreground = (Brush)Application.Current.Resources[string.IsNullOrWhiteSpace(current) ? "Ink3Brush" : "InkBrush"];
            if (!string.IsNullOrWhiteSpace(current)) pathText.ToolTip = current;
            body.Children.Add(pathText);
            Divider(body);
        }
        private CardExpander OriginalExpander(string title, string description, SymbolRegular symbol, StackPanel body)
        {
            SectionCount++;
            var expander = new CardExpander { Header = Header(title, description), Icon = new SymbolIcon(symbol), Margin = new Thickness(0, 0, 0, 12), ContentPadding = new Thickness(0), Content = body };
            content.Children.Add(expander); return expander;
        }
        private void Divider(StackPanel parent) { parent.Children.Add(new Separator { Margin = new Thickness(-18, 0, -18, 0), BorderThickness = new Thickness(0, 1, 0, 0) }); }
        private void Render()
        {
            loading = true; content.Children.Clear(); SectionCount = 0;
            content.Margin = (Thickness)Application.Current.FindResource("PagePadding");
            Heading(L("软件设置", "Software settings"));
            ComboBox language = Combo(new[] { "简体中文", "English" }, new[] { "zh-CN", "en-US" }, settings.Language, delegate(string mode) { settings.Language = mode; Save(); translateNavigation(mode); Render(); }); language.Width = 200;
            OriginalCard(L("软件UI语言", "UI Language"), "UI Language", language, SymbolRegular.Globe24);

            StackPanel backgroundBody = new StackPanel();
            var backgroundExpander = OriginalExpander(L("主窗口自定义背景", "Custom window background"), L("使用本地图片装饰软件主窗口，可调整透明度和填充方式", "Use a local image and adjust opacity and scaling"), SymbolRegular.Image24, backgroundBody);
            backgroundExpander.IsExpanded = true;
            StackPanel pathAndButtons = new StackPanel();
            StackPanel imageButtons = new StackPanel { Orientation = Orientation.Horizontal };
            imageButtons.Children.Add(FluentButton(L("选择图片", "Choose image"), delegate
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
                if (dialog.ShowDialog(window) == true)
                {
                    string previous = settings.ImagePath; settings.ImagePath = dialog.FileName; ApplyBackground();
                    if (imageError != "") { settings.ImagePath = previous; ApplyBackground(); MessageBox.Show(window, L("无法读取图片，请重新选择。", "Cannot load the image. Choose another file.")); return; }
                    settings.BackgroundEnabled = true; Save(); ApplyBackground(); Render();
                }
            }));
            var clear = FluentButton(L("清除", "Clear"), delegate { settings.ImagePath = ""; settings.BackgroundEnabled = false; Save(); ApplyBackground(); Render(); }); clear.Margin = new Thickness(8, 0, 0, 0); imageButtons.Children.Add(clear);
            backgroundBody.Children.Add(Row(L("启用背景图片", "Enable background image"), L("背景图层独立于文字与控件", "Background opacity does not affect text or controls"), Switch(settings.BackgroundEnabled, delegate(bool enabled) { settings.BackgroundEnabled = enabled; Save(); ApplyBackground(); })));
            Divider(backgroundBody);
            backgroundBody.Children.Add(Row(L("背景图片", "Background image"), L("支持常见图像格式", "Supports common image formats"), imageButtons));
            // Only the file name is shown as a plain, non-editable label: the full path stays
            // in the settings file, never on screen, and the name itself cannot be edited here.
            string imageName = ShortImageName(settings.ImagePath);
            bool hasName = imageName.Length > 0;
            var imagePath = new System.Windows.Controls.TextBlock
            {
                Text = hasName ? imageName : L("尚未选择背景图片", "No background image selected"),
                Tag = "BackgroundImageName",
                ToolTip = hasName ? imageName : null,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16, 0, 40, 16)
            };
            imagePath.Foreground = (Brush)Application.Current.Resources[hasName ? "InkBrush" : "Ink3Brush"];
            backgroundBody.Children.Add(imagePath);
            if (imageError != "") backgroundBody.Children.Add(Text(L("背景图片不可用，请重新选择。", "Background image unavailable. Choose it again."), true));
            Divider(backgroundBody);
            Grid opacityPanel = new Grid { Width = 200 }; opacityPanel.ColumnDefinitions.Add(new ColumnDefinition()); opacityPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 1,
                Value = settings.Opacity,
                SmallChange = 0.01,
                LargeChange = 0.05,
                IsMoveToPointEnabled = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var percent = Text(settings.Opacity.ToString("P0"), false); Grid.SetColumn(percent, 1); opacityPanel.Children.Add(slider); opacityPanel.Children.Add(percent);
            slider.ValueChanged += delegate { if (!loading) { settings.Opacity = slider.Value; percent.Text = settings.Opacity.ToString("P0"); background.Opacity = settings.Opacity; } };
            // DragCompleted covers thumb dragging; the left-button-up handler persists track/button steps.
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate { Save(); }));
            slider.PreviewMouseLeftButtonUp += delegate { Save(); };
            backgroundBody.Children.Add(Row(L("背景不透明度", "Background opacity"), L("数值越低，背景越淡，界面文字越清晰", "A lower value makes the background fainter"), opacityPanel));
            Divider(backgroundBody);
            var scaling = Combo(new[] { L("填充", "Fill"), L("等比填充", "Uniform to fill"), L("等比适应", "Uniform"), L("原始尺寸", "Original size") }, new[] { "Fill", "UniformToFill", "Uniform", "None" }, settings.Stretch, delegate(string mode) { settings.Stretch = mode; Save(); ApplyBackground(); }); scaling.Width = 200;
            backgroundBody.Children.Add(Row(L("图片填充方式", "Image scaling"), L("控制图片在主窗口中的缩放和裁切方式", "Controls scaling and cropping in the main window"), scaling));

            StackPanel toolBody = new StackPanel();
            var toolExpander = OriginalExpander(L("工具本地路径", "Tool locations"), L("可覆盖各工具的本地程序位置，留空使用默认路径", "Override the local executable; leave empty for the default path"), SymbolRegular.AppGeneric24, toolBody);
            toolExpander.IsExpanded = true;
            ToolLocationRow(toolBody, "翻译工具箱", () => settings.TranslateExe, v => settings.TranslateExe = v);
            ToolLocationRow(toolBody, "雾锁王国工具箱", () => settings.EnshroudedExe, v => settings.EnshroudedExe = v);
            ToolLocationRow(toolBody, "万物工厂工具箱", () => settings.FactoryExe, v => settings.FactoryExe = v);
            ToolLocationRow(toolBody, "物品查看器", () => settings.ItemsExe, v => settings.ItemsExe = v);
            ToolLocationRow(toolBody, "UI模板", () => settings.UITemplateExe, v => settings.UITemplateExe = v);
            ToolLocationRow(toolBody, "万物工厂存档管理器", () => settings.SaveManagerExe, v => settings.SaveManagerExe = v);
            ToolLocationRow(toolBody, "地球末日存档工具箱", () => settings.LdoeExe, v => settings.LdoeExe = v);

            OriginalCard(L("退出时最小化到系统托盘", "Minimize to tray on close"), L("启用后关闭窗口继续运行，右键托盘图标退出", "Close to hide; right-click the tray icon to exit"), Switch(settings.ExitToTray, delegate(bool enabled) { settings.ExitToTray = enabled; Save(); }), SymbolRegular.WindowApps24);
            System.Windows.Controls.Button checkUpdateButton = null;
            checkUpdateButton = FluentButton(L("检查更新", "Check for updates"), delegate
            {
                checkUpdateButton.IsEnabled = false;
                Task.Run(delegate
                {
                    var remote = SelfUpdateChecker.FetchRemote(guest: false);
                    window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        checkUpdateButton.IsEnabled = true;
                        if (remote == null)
                        {
                            MessageBox.Show(window, L("检查更新失败，请检查网络后重试。", "Failed to check for updates. Check your network and try again."), L("设置", "Settings"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                        else if (!SelfUpdateChecker.IsRemoteNewer(remote))
                        {
                            MessageBox.Show(window, L("当前已是最新版本（" + AppVersion.Label(false) + "）。", "You are on the latest version (" + AppVersion.Label(true) + ")."), L("设置", "Settings"), System.Windows.MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                        else
                        {
                            var ans = MessageBox.Show(window, L("检测到新版本 " + remote.RemoteTag + "：\n" + remote.RemoteAssetName + "\n\n是否下载新版本？", "New version " + remote.RemoteTag + " detected:\n" + remote.RemoteAssetName + "\n\nDownload the new version?"), L("设置", "Settings"), System.Windows.MessageBoxButton.YesNo, MessageBoxImage.Question);
                            if (ans == System.Windows.MessageBoxResult.Yes)
                            {
                                var app = Application.Current as ToolboxApp;
                                if (app != null) app.DownloadSelfUpdate(remote);
                            }
                        }
                    }));
                });
            });
            OriginalCard(L("检查更新", "Check for updates"), L("检查实用工具箱自身是否有云端新版本", "Check whether a newer Toolbox version is available in the cloud"), checkUpdateButton, SymbolRegular.ArrowSync24);
            OriginalCard(L("开始菜单快捷方式", "Start menu shortcut"), L("在开始菜单创建实用工具箱快捷方式，便于快速启动", "Create a Start menu shortcut for quick launch"), FluentButton(L("添加到开始菜单", "Add to Start menu"), delegate
            {
                bool ok = Shortcut.Create();
                if (ok)
                    MessageBox.Show(window, L("已添加到开始菜单", "Added to the Start menu."), L("设置", "Settings"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                else
                    MessageBox.Show(window, L("未能创建开始菜单快捷方式，请重试或手动固定到开始菜单", "Failed to create the Start menu shortcut. Retry or pin it manually."), L("设置", "Settings"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }), SymbolRegular.AppFolder24);
            Heading(L("帮助", "Help"));
            OriginalCard(L("更新日志", "Changelog"), L("当前版本 " + AppVersion.Label(false), "Current version: " + AppVersion.Label(true)), FluentButton(L("查看更新日志", "View changelog"), delegate { ChangelogDialog.Show(window, settings.Language); }), SymbolRegular.DocumentBulletList24);
            OriginalCard(L("关于实用工具箱", "About Toolbox"), L("查看作者资料、项目概况与许可证信息", "Author, overview and license information"), FluentButton(L("查看", "View"), delegate { ChangelogDialog.ShowAbout(window, settings.Language); }), SymbolRegular.Info24);
            loading = false;
        }
    }
}

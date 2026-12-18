using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Toolbox
{
    // 主页：顶部圆角头图、分区标题，下方大背景框内每行四个工具卡片。
    public sealed class HomePage : Page
    {
        private readonly List<ToolInfo> tools;
        private UniformGrid grid;
        private bool refreshing;
        private Task refreshTask = Task.CompletedTask;
        private readonly Dictionary<string, TextBlock> percentLabels = new Dictionary<string, TextBlock>();
        private Wpf.Ui.Controls.Button refreshButton;
        private SymbolIcon refreshIcon;
        private Wpf.Ui.Controls.Button guestButton;
        private SymbolIcon guestIcon;
        private bool guestMode;
        internal Task RefreshTask { get { return refreshTask; } }
        internal IReadOnlyList<ToolInfo> Tools { get { return tools; } }
        internal void RefreshCards() { RenderGrid(); }

        public HomePage(ToolboxSettings settings)
        {
            tools = ToolCatalog.Build();
            foreach (var tool in tools)
            {
                switch (tool.Key)
                {
                    case "translate": tool.CustomExe = settings.TranslateExe; break;
                    case "enshrouded": tool.CustomExe = settings.EnshroudedExe; break;
                    case "factory": tool.CustomExe = settings.FactoryExe; break;
                    case "items": tool.CustomExe = settings.ItemsExe; break;
                    case "uitemplate": tool.CustomExe = settings.UITemplateExe; break;
                    case "savemanager": tool.CustomExe = settings.SaveManagerExe; break;
                }
                ToolCatalog.RefreshLocal(tool, guestMode);
            }
            Content = Build();
            refreshing = true;
            _ = CheckRemoteAsync();
        }

        private ScrollViewer Build()
        {
            var panel = new StackPanel { Margin = (Thickness)Application.Current.FindResource("PagePadding") };
            panel.Children.Add(BuildTitle());
            panel.Children.Add(BuildAppBox());

            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                Content = panel
            };
        }

        // 启动后后台拉取各仓库最新 Release，完成后回主线程恢复卡片。
        private async Task CheckRemoteAsync()
        {
            await Task.Run(delegate
            {
                foreach (var tool in tools)
                {
                    ToolCatalog.CheckRemote(tool, guestMode);
                    ToolCatalog.SearchLocal(tool, guestMode);
                }
            });
            if (Application.Current == null) return;
            await Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                refreshing = false;
                RenderGrid();
                RestoreRefreshButton();
            }));
        }

        // 点击刷新：重新检测各工具本地状态与仓库最新版本。
        private async Task DoRefresh()
        {
            if (refreshing) return;
            refreshing = true;
            SetRefreshButton();
            RenderGrid();
            await Task.Run(delegate
            {
                foreach (var tool in tools)
                {
                    ToolCatalog.RefreshLocal(tool, guestMode);
                    ToolCatalog.CheckRemote(tool, guestMode);
                    ToolCatalog.SearchLocal(tool, guestMode);
                }
            });
            if (Application.Current == null) return;
            await Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                refreshing = false;
                RenderGrid();
                RestoreRefreshButton();
            }));
        }

        private Grid BuildTitle()
        {
            var titleGrid = new Grid { Margin = new Thickness(0, 4, 0, 16) };
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "实用工具",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.Foreground = (Brush)Application.Current.Resources["InkBrush"];
            Grid.SetColumn(title, 0);
            titleGrid.Children.Add(title);

            guestIcon = new SymbolIcon(SymbolRegular.Eye24) { FontSize = 18 };
            guestButton = new Wpf.Ui.Controls.Button
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 0,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(10, 6, 10, 6),
                ToolTip = "切换游客视图",
                Content = guestIcon
            };
            guestButton.Click += delegate { _ = ToggleGuest(); };

            refreshIcon = new SymbolIcon(SymbolRegular.ArrowSync24) { FontSize = 18 };
            refreshButton = new Wpf.Ui.Controls.Button
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 0,
                Padding = new Thickness(10, 6, 10, 6),
                ToolTip = "刷新最新版本",
                Content = refreshIcon
            };
            refreshButton.Click += delegate { _ = DoRefresh(); };

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(guestButton);
            actions.Children.Add(refreshButton);
            Grid.SetColumn(actions, 1);
            titleGrid.Children.Add(actions);
            return titleGrid;
        }

        // 切换游客视图：模拟全新电脑、无本机凭据与已装成品时的界面状态。
        internal async Task ToggleGuest()
        {
            guestMode = !guestMode;
            UpdateGuestButton();
            refreshing = true;
            SetRefreshButton();
            RenderGrid();
            await Task.Run(delegate
            {
                foreach (var tool in tools)
                {
                    ToolCatalog.RefreshLocal(tool, guestMode);
                    ToolCatalog.CheckRemote(tool, guestMode);
                    ToolCatalog.SearchLocal(tool, guestMode);
                }
            });
            if (Application.Current == null) return;
            await Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                refreshing = false;
                RenderGrid();
                RestoreRefreshButton();
            }));
        }

        // 本人视图用眼睛图标；游客视图用闭眼图标并高亮按钮背景。
        private void UpdateGuestButton()
        {
            if (guestButton == null) return;
            guestIcon.Symbol = guestMode ? SymbolRegular.EyeOff24 : SymbolRegular.Eye24;
            guestButton.Background = guestMode ? (Brush)Application.Current.Resources["RailActiveBrush"] : Brushes.Transparent;
        }

        // 刷新中：禁用按钮并让同步箭头持续旋转，等价于 Element UI 的刷新旋转态。
        private void SetRefreshButton()
        {
            if (refreshButton != null) refreshButton.IsEnabled = false;
            if (refreshIcon == null) return;
            var transform = new RotateTransform { CenterX = 12, CenterY = 12 };
            refreshIcon.RenderTransform = transform;
            var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1))) { RepeatBehavior = RepeatBehavior.Forever };
            refreshIcon.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, spin);
        }

        private void RestoreRefreshButton()
        {
            if (refreshButton != null) refreshButton.IsEnabled = true;
            if (refreshIcon == null) return;
            refreshIcon.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
            refreshIcon.RenderTransform = null;
        }

        // 大背景框：承载全部工具卡片网格，每行四个。
        private Border BuildAppBox()
        {
            grid = new UniformGrid { Columns = 4 };
            RenderGrid();
            return new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(20),
                Background = (Brush)Application.Current.Resources["RowHoverBrush"],
                Child = grid
            };
        }

        private void RenderGrid()
        {
            if (grid == null) return;
            grid.Children.Clear();
            foreach (var tool in tools) grid.Children.Add(BuildCard(tool));
        }

        // 工具卡片：自带 ico 头像 + 名称 + 版本状态 + 三态按钮。
        private Border BuildCard(ToolInfo tool)
        {
            var avatar = new System.Windows.Controls.Image
            {
                Width = 64,
                Height = 64,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Source = ToolCatalog.LoadIcon(tool.IconFile)
            };

            var name = new TextBlock
            {
                Text = tool.Name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            name.Foreground = (Brush)Application.Current.Resources["InkBrush"];

            var status = new TextBlock
            {
                Text = StatusText(tool),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            status.Foreground = (Brush)Application.Current.Resources["Ink3Brush"];

            var button = BuildActionButton(tool);

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 16, 8, 16) };
            stack.Children.Add(avatar);
            stack.Children.Add(name);
            stack.Children.Add(status);
            stack.Children.Add(button);

            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(8),
                Background = (Brush)Application.Current.Resources["ChipBackgroundBrush"],
                BorderBrush = (Brush)Application.Current.Resources["HairBrush"],
                BorderThickness = new Thickness(1),
                Child = stack
            };
        }

        private static string StatusText(ToolInfo tool)
        {
            if (tool.LocalExists) return tool.HasRemoteRelease ? "已安装 · 最新 " + tool.LatestTag : "已安装";
            if (tool.HasRemoteRelease) return "最新 " + tool.LatestTag;
            return "暂未发布";
        }

        // 刷新中：卡片按钮位置显示圆环加载动画，不可点击。
        private FrameworkElement BuildLoading()
        {
            var ring = new ProgressRing
            {
                Width = 22,
                Height = 22,
                IsIndeterminate = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            ring.SetResourceReference(ProgressRing.ForegroundProperty, "SystemAccentColorPrimaryBrush");
            var holder = new StackPanel { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Center };
            holder.Children.Add(ring);
            return holder;
        }

        // 本地有 exe -> 打开；下载中 -> 圆环+百分比；否则远端有 Release -> 下载；都不满足 -> 置灰未发布。
        private FrameworkElement BuildActionButton(ToolInfo tool)
        {
            if (tool.IsDownloading) return BuildDownloading(tool);
            if (refreshing) return BuildLoading();
            var button = new Wpf.Ui.Controls.Button
            {
                MinWidth = 96,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };

            if (tool.LocalExists)
            {
                var icon = new SymbolIcon(SymbolRegular.Play24) { FontSize = 16 };
                var label = new TextBlock { Text = "打开", Margin = new Thickness(6, 0, 0, 0) };
                var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                content.Children.Add(icon);
                content.Children.Add(label);
                button.Content = content;
                button.Click += delegate { LaunchLocal(tool); };
            }
            else if (tool.HasRemoteRelease)
            {
                var icon = new SymbolIcon(SymbolRegular.ArrowDownload24) { FontSize = 16 };
                var label = new TextBlock { Text = "下载", Margin = new Thickness(6, 0, 0, 0) };
                var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                content.Children.Add(icon);
                content.Children.Add(label);
                button.Content = content;
                button.Click += delegate { StartDownload(tool); };
            }
            else
            {
                button.Content = "未发布";
                button.IsEnabled = false;
            }
            return button;
        }

        // 下载中：圆环加载动画 + 实时百分比文字，不跳转浏览器。
        private FrameworkElement BuildDownloading(ToolInfo tool)
        {
            var ring = new ProgressRing
            {
                Width = 22,
                Height = 22,
                IsIndeterminate = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            ring.SetResourceReference(ProgressRing.ForegroundProperty, "SystemAccentColorPrimaryBrush");
            var percent = new TextBlock
            {
                Text = tool.DownloadProgress + "%",
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            percentLabels[tool.Key] = percent;

            var cancelIcon = new SymbolIcon(SymbolRegular.Stop24) { FontSize = 13 };
            var cancelLabel = new TextBlock { Text = "取消", Margin = new Thickness(5, 0, 0, 0) };
            var cancelContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cancelContent.Children.Add(cancelIcon);
            cancelContent.Children.Add(cancelLabel);
            var cancelButton = new Wpf.Ui.Controls.Button
            {
                MinWidth = 0,
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 10, 0, 0),
                ToolTip = "取消下载",
                Content = cancelContent
            };
            cancelButton.Click += delegate { tool.CancelRequested = true; };

            var panel = new StackPanel { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(ring);
            panel.Children.Add(percent);
            panel.Children.Add(cancelButton);
            return panel;
        }

        // 后台内置下载：流式落盘到 Downloads，进度回主线程刷新百分比，完成后恢复「打开」。
        private async void StartDownload(ToolInfo tool)
        {
            if (tool.IsDownloading) return;
            tool.IsDownloading = true;
            tool.CancelRequested = false;
            tool.DownloadProgress = 0;
            RenderGrid();
            try
            {
                await Task.Run(() => ToolCatalog.Download(tool, p =>
                {
                    tool.DownloadProgress = p;
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        TextBlock label;
                        if (percentLabels.TryGetValue(tool.Key, out label) && label != null) label.Text = p + "%";
                    }));
                }));
                ToolCatalog.RefreshLocal(tool, guestMode);
            }
            catch (OperationCanceledException)
            {
                // 用户取消：清理半成品临时文件，不弹错误提示。
                try { var part = tool.LocalExePath + ".part"; if (File.Exists(part)) File.Delete(part); } catch { }
                tool.DownloadProgress = 0;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("下载 " + tool.Name + " 失败：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            tool.IsDownloading = false;
            RenderGrid();
        }

        private static void LaunchLocal(ToolInfo tool)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = tool.EffectiveExe, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("无法打开 " + tool.Name + "：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void RenderLanguage()
        {
            // 标题与条目为中文，语言切换后续再接。
        }

        // 自检入口：立即进入刷新加载态并后台重检，便于截图核对加载环。
        internal void TriggerRefresh() { refreshTask = DoRefresh(); }

        // 模板骨架没有额外业务数据需要校验，保留空入口供启动流程调用。
        internal void Verify() { }
    }
}

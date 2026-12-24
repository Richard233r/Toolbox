using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;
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
    // 实用工具箱：标题栏操作、工具列表与按行更新的下载进度。
    public sealed class HomePage : Page
    {
        private readonly List<ToolInfo> tools;
        private readonly NotificationCenter notifications;
        private StackPanel grid;
        private readonly bool verification;
        private bool compact;
        private readonly HashSet<string> pending = new HashSet<string>();
        private static readonly Brush Mint = Paint("#78EDD0");
        private static Brush Paint(string color) => (Brush)new BrushConverter().ConvertFromString(color);
        private static string[] glyph={"M2,5 H14 M8,2 V5 M4,8 Q7,14 12,16 M12,5 Q11,13 2,17 M12,22 L17,10 22,22 M14,18 H20","M2,19 L9,6 14,14 17,9 23,19 Z M6,12 L9,13 11,10 M16,4 A1,1 0 1 0 18,4 A1,1 0 1 0 16,4","M3,21 V4 H7 L8,12 14,8 V12 L21,8 V21 Z M7,16 H8 M12,16 H13 M17,16 H18","M3,7 L12,2 21,7 V17 L12,22 3,17 Z M3,7 L12,12 21,7 M12,12 V22 M8,4.5 L17,9.5","M2,4 H22 V20 H2 Z M2,9 H22 M9,9 V20","M4,3 H16 L21,8 V21 H3 V3 Z M8,3 V10 H16 V3 M8,21 V14 H16 V21","M12,2.5 L19.5,5.5 V11.5 C19.5,16 16,19.5 12,21.5 C8,19.5 4.5,16 4.5,11.5 V5.5 Z"};
        private static readonly string[] notes = { "提取、编辑和保存模组译文", "管理雾锁王国的游戏工具", "快速访问万物工厂常用功能", "查询物品名称与详细信息", "预览和调试桌面界面", "整理与管理万物工厂存档", "修改与管理地球末日生存存档" };
        private bool refreshing;
        private Task refreshTask = Task.CompletedTask;
        private readonly Dictionary<string, TextBlock> percentLabels = new Dictionary<string, TextBlock>();
        private Wpf.Ui.Controls.Button refreshButton;
        private SymbolIcon refreshIcon;
        private Wpf.Ui.Controls.Button guestButton;
        private SymbolIcon guestIcon;
        private bool guestMode;
        // 本机无本人凭据（GitHub token）时锁定到游客视图：强制游客且禁止切回本人主视图。
        private bool guestLocked;
        private readonly ToolboxSettings settings;
        private readonly Action<ToolInfo> recordDownloaded;
        // 左侧辅助图标（文件夹定位 / 下载进度环）固定左移距离，40 为最合理位置，不再提供滑块调节。
        private const double FolderIconOffset = 40;
        internal Task RefreshTask { get { return refreshTask; } }
        internal IReadOnlyList<ToolInfo> Tools { get { return tools; } }
        internal void RefreshCards() { RenderGrid(); }

        public HomePage(ToolboxSettings settings, StackPanel actions, NotificationCenter notifications, bool verification, Action<ToolInfo> recordDownloaded)
        {
            this.verification = verification;
            this.notifications = notifications;
            this.settings = settings;
            this.recordDownloaded = recordDownloaded;
            tools = ToolCatalog.Build();
            ApplyCredentialGuardState();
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
                    case "ldoe": tool.CustomExe = settings.LdoeExe; break;
                }
                string persisted;
                if (settings.Downloaded.TryGetValue(tool.Key, out persisted)) tool.PersistedExe = persisted;
                if (!verification)
                {
                    ToolCatalog.RefreshLocal(tool, guestMode);
                    // 启动即把全部工具标记为待自检：在所有自检完成前，卡片一律展示加载态，
                    // 不先按本地或「未发布」状态闪现。
                    pending.Add(tool.Key);
                }
            }
            BuildActions(actions);
            UpdateGuestButton();
            grid = new StackPanel();
            var scroll = new ScrollViewer
            {
                Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly
            };
            Content = new Border { CornerRadius = new CornerRadius(16), Background = Paint("#EE1B242E"), Child = scroll, MaxHeight = 561, VerticalAlignment = VerticalAlignment.Top };
            SizeChanged += delegate
            {
                bool narrow = ActualWidth < 710;
                if (compact != narrow) { compact = narrow; RenderGrid(); }
            };
            TriggerRefresh();
        }

        // 自检只模拟界面状态，不访问仓库或启动外部程序。
        private async Task RefreshTools()
        {
            if (verification)
            {
                await Task.Delay(120);
                foreach (var t in tools)
                {
                    t.LocalExists = !guestMode && t.Key == "factory";
                    t.LatestTag = (guestMode && t.IsPrivate) || t.Repo == "" ? "" : "v1.0.0";
                    t.DownloadUrl = t.HasRemoteRelease ? "https://example.invalid/sample.exe" : "";
                    ToolCatalog.EvaluateUpdate(t, guestMode);
                }
                return;
            }
            // 所有待自检工具并行发起：本地识别、远端 Release 解析、家族扫描同时进行，
            // 全部完成后统一刷新界面；期间卡片保持加载态。
            var tasks = tools.Where(tool => pending.Contains(tool.Key)).Select(tool => Task.Run(delegate
            {
                ToolCatalog.RefreshLocal(tool, guestMode);
                ToolCatalog.CheckRemote(tool, guestMode);
                ToolCatalog.SearchLocal(tool, guestMode);
                ToolCatalog.EvaluateUpdate(tool, guestMode);
            }));
            await Task.WhenAll(tasks);
            foreach (var tool in tools) pending.Remove(tool.Key);
        }

        private async Task DoRefresh(bool manual)
        {
            if (refreshing) return;
            refreshing = true;
            // 全局刷新先按本机凭据重判：无本人凭据则强制游客并锁定，有凭据则解除锁定。
            ApplyCredentialGuardState();
            foreach (var tool in tools) if (!tool.IsDownloading) pending.Add(tool.Key);
            SetRefreshButton();
            UpdateGuestButton();
            RenderGrid();
            try { await RefreshTools(); }
            finally
            {
                pending.Clear();
                refreshing = false;
                UpdateGuestButton();
                RenderGrid();
                RestoreRefreshButton();
            }
            // 仅手动点击刷新时给出结果反馈：有更新走铃铛通知，无更新弹窗提示已一致。
            if (manual) ReportRefreshResult();
        }

        // 刷新完成后的反馈：可更新工具写入铃铛通知；没有可更新项且确有云端版本时提示已一致。
        private void ReportRefreshResult()
        {
            if (verification) return;
            var updates = tools.FindAll(t => t.UpdateAvailable);
            if (updates.Count > 0)
            {
                foreach (var t in updates)
                    notifications.AddNotification("发现新版本", t.Name + " 可更新到 " + t.LatestTag);
                return;
            }
            bool anyRemote = tools.Exists(t => t.HasRemoteRelease);
            if (anyRemote)
                System.Windows.MessageBox.Show("当前本地已和云端版本一致", "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BuildActions(StackPanel actions)
        {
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
                Content = null
            };
            refreshButton.Click += delegate { _ = DoRefresh(true); };

            foreach (var b in new[] { guestButton, refreshButton })
            {
                b.BorderThickness = new Thickness(0);
                b.Background = Brushes.Transparent;
                b.Foreground = Paint("#C5D0DC");
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(refreshIcon);
            row.Children.Add(new TextBlock { Text = "刷新版本", Margin = new Thickness(7,0,0,0) });
            refreshButton.Content = row;
            actions.Children.Add(guestButton);
            actions.Children.Add(refreshButton);
        }

        internal async Task ToggleGuest()
        {
            // 凭据锁定状态下禁止切回本人主视图（按钮已置灰，此处双保险）。
            if (guestLocked) return;
            if (refreshing) return;
            // 下载进行中不允许切换视图：顶部居中 toast 提示，不翻视图。
            if (tools.Any(t => t.IsDownloading))
            {
                ToastService.Show(Window.GetWindow(this), "正在下载.等待下载完成后再切换");
                return;
            }
            guestMode = !guestMode;
            UpdateGuestButton();
            await DoRefresh(false);
        }
        // 本人视图用眼睛图标；游客视图用闭眼图标并高亮按钮背景。凭据锁定时置灰禁用并提示。
        private void UpdateGuestButton()
        {
            if (guestButton == null) return;
            guestIcon.Symbol = guestMode ? SymbolRegular.EyeOff24 : SymbolRegular.Eye24;
            guestButton.Background = guestMode ? (Brush)Application.Current.Resources["RailActiveBrush"] : Brushes.Transparent;
            guestButton.IsEnabled = !guestLocked && !refreshing;
            guestButton.ToolTip = guestLocked ? "本机无登录凭据，已锁定游客视图" : "切换游客视图";
        }

        // 按本机 GitHub 凭据判定视图锁定：自检模式不参与；无凭据强制游客并锁定，有凭据解除锁定。
        private void ApplyCredentialGuardState()
        {
            if (verification) { guestLocked = false; return; }
            bool hasCredential = !string.IsNullOrEmpty(ToolCatalog.ReadCredentialToken());
            guestLocked = !hasCredential;
            if (guestLocked) guestMode = true;
        }

        // 刷新中：禁用按钮并让同步箭头持续旋转，等价于 Element UI 的刷新旋转态。
        private void SetRefreshButton()
        {
            if (refreshButton != null) refreshButton.IsEnabled = false;
            if (refreshIcon == null) return;
            var transform = new RotateTransform();
            refreshIcon.RenderTransformOrigin = new Point(.5,.5);
            refreshIcon.RenderTransform = transform;
            var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1))) { RepeatBehavior = RepeatBehavior.Forever };
            transform.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        private void RestoreRefreshButton()
        {
            if (refreshButton != null) refreshButton.IsEnabled = true;
            if (refreshIcon == null) return;
            refreshIcon.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            refreshIcon.RenderTransform = null;
        }

        private static TextBlock Label(string text, double size, string color, bool strong = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Paint(color),
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }

        private Grid Columns(FrameworkElement first, FrameworkElement middle, FrameworkElement last)
        {
            var g = new Grid { Margin = new Thickness(24,0,24,0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(compact ? 0 : 56, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            Grid.SetColumn(middle,1);
            Grid.SetColumn(last,2);
            last.HorizontalAlignment = HorizontalAlignment.Center;
            last.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(first);
            if (!compact) g.Children.Add(middle);
            g.Children.Add(last);
            return g;
        }

        private void RenderGrid()
        {
            if (grid == null) return;
            grid.Children.Clear();
            percentLabels.Clear();
            var header = Columns(Label("工具名称",14,"#B6C6D9"),Label("功能简介",14,"#B6C6D9"),Label("操作",14,"#B6C6D9"));
            grid.Children.Add(new Border { Child = header, Height = 45, CornerRadius = new CornerRadius(16,16,0,0), Background = Paint("#24303D") });
            for (int i=0; i<tools.Count; i++)
            {
                var tool = tools[i];
                var icon = new Canvas { Width = 24, Height = 24 };
                icon.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(glyph[i]), Stroke = Mint,
                    StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                var name = new StackPanel { Margin = new Thickness(57,0,8,0), VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(Label(tool.Name,17,"#F4F8FC",true));
                var status = Label(tool.IsDownloading ? "正在下载" : pending.Contains(tool.Key) ? "正在检查版本…" : StatusText(tool),12,"#A4B5C7");
                status.Margin = new Thickness(0,3,0,0);
                status.ToolTip = status.Text;
                name.Children.Add(status);
                var first = new Grid { ToolTip = notes[i] };
                first.Children.Add(new Viewbox { Width=27, Height=27, Child=icon, HorizontalAlignment=HorizontalAlignment.Left, Margin=new Thickness(7,0,0,0) });
                first.Children.Add(name);
                var columns = Columns(first,Label(notes[i],15,"#AFBDCC"),BuildActionButton(tool));
                var row = new Border { Height=86, Child=columns, Background=Brushes.Transparent,
                    BorderBrush=Paint("#303B47"), BorderThickness=new Thickness(0,0,0,i==tools.Count-1 ? 0 : 1),
                    CornerRadius=i==tools.Count-1 ? new CornerRadius(0,0,16,16) : new CornerRadius(0) };
                row.MouseEnter += delegate { row.Background = Paint("#263442"); };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                grid.Children.Add(row);
            }
        }
        private static string StatusText(ToolInfo tool)
        {
            if (tool.LocalExists) return tool.UpdateAvailable ? "可更新 " + tool.LatestTag : tool.HasRemoteRelease ? "已安装 · 最新 " + tool.LatestTag : "已安装";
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
                Margin = new Thickness(0)
            };
            ring.Foreground = Mint;
            var holder = new StackPanel { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Center };
            holder.Children.Add(ring);
            return holder;
        }

        // 胶囊整列居中、位置上下统一；可选左侧辅助图标（文件夹/进度环/加载图标）置于左侧固定列，不挤压、不推动胶囊。
        private Grid WrapWithLeftIcon(FrameworkElement capsule, FrameworkElement icon)
        {
            var panel = new Grid { Width = 150, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            capsule.HorizontalAlignment = HorizontalAlignment.Center;
            capsule.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(capsule);
            if (icon != null)
            {
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                icon.VerticalAlignment = VerticalAlignment.Center;
                panel.Children.Add(icon);
            }
            return panel;
        }

        // 本地有 exe -> 打开；下载中 -> 圆环+百分比；否则远端有 Release -> 下载；都不满足 -> 置灰未发布。
        private FrameworkElement BuildActionButton(ToolInfo tool)
        {
            if (tool.IsDownloading) return BuildDownloading(tool);
            if (tool.PendingRestart) return BuildRestart(tool);
            if (pending.Contains(tool.Key)) return BuildLoading();
            // 游客视图下的私有仓库：不采信本机或 Downloads 成品，置灰未发布并悬停提示。
            if (tool.IsPrivate && guestMode)
            {
                var privateButton = new Wpf.Ui.Controls.Button
                {
                    Width = 112, Height = 38, CornerRadius = new CornerRadius(19),
                    Background = Paint("#303D49"), BorderThickness = new Thickness(0),
                    Foreground = Paint("#C5D0DC"), FontSize = 15, FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0),
                    Content = "未发布", IsEnabled = false,
                    ToolTip = "当前仓库为私有,如有需求,联系开发者"
                };
                ToolTipService.SetShowOnDisabled(privateButton, true);
                return privateButton;
            }
            var button = new Wpf.Ui.Controls.Button
            {
                Width = 112, Height = 38, CornerRadius = new CornerRadius(19),
                Background = Mint, Foreground = Paint("#0F322E"), BorderThickness = new Thickness(0),
                FontSize = 15, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0)
            };

            if (tool.LocalExists)
            {
                var icon = tool.UpdateAvailable
                    ? new SymbolIcon(SymbolRegular.ArrowDownload24) { FontSize = 16 }
                    : new SymbolIcon(SymbolRegular.Play24) { FontSize = 16 };
                var label = new TextBlock { Text = tool.UpdateAvailable ? "更新" : "打开", Margin = new Thickness(6, 0, 0, 0) };
                var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                content.Children.Add(icon);
                content.Children.Add(label);
                button.Content = content;
                button.Click += delegate { if (!verification) { if (tool.UpdateAvailable) StartDownload(tool); else LaunchLocal(tool, guestMode); } };

                // 文件夹定位按钮仅在本地确有可打开的下载包时才显示；图标居左成列，不挤压、不推动胶囊位置。
                bool hasLocal = File.Exists(tool.OpenExe(guestMode));
                if (hasLocal)
                {
                    var folderIcon = new SymbolIcon(SymbolRegular.Folder24) { FontSize = 18, Foreground = Paint("#C5D0DC"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    var folderButton = new Border
                    {
                        Width = 26, Height = 38, Padding = new Thickness(0),
                        Background = Brushes.Transparent,
                        ToolTip = "打开文件所在位置",
                        Child = folderIcon,
                        Margin = new Thickness(4 - FolderIconOffset, 0, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    folderButton.MouseLeftButtonUp += delegate { if (!verification) RevealInFolder(tool, guestMode); };

                    // 胶囊宽度与下载按钮一致（112），整列居中；文件夹图标置于左侧固定列。
                    button.Width = 112;
                    return WrapWithLeftIcon(button, folderButton);
                }
                button.Width = 112;
                return button;
            }
            else if (tool.HasRemoteRelease && !string.IsNullOrWhiteSpace(tool.DownloadUrl))
            {
                var icon = new SymbolIcon(SymbolRegular.ArrowDownload24) { FontSize = 16 };
                var label = new TextBlock { Text = "下载", Margin = new Thickness(6, 0, 0, 0) };
                var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                content.Children.Add(icon);
                content.Children.Add(label);
                button.Content = content;
                button.Click += delegate { if (!verification) StartDownload(tool); };
            }
            else
            {
                button.Background = Paint("#303D49");
                button.Content = tool.HasRemoteRelease ? "暂无附件" : "未发布";
                button.IsEnabled = false;
                // 游客视图下的私有仓库：灰色按钮悬停提示私有属性与联系渠道。
                if (tool.IsPrivate && guestMode)
                {
                    button.ToolTip = "当前仓库为私有,如有需求,联系开发者";
                    // 禁用按钮默认不弹 tooltip，开启 ShowOnDisabled 以保证悬停可见。
                    ToolTipService.SetShowOnDisabled(button, true);
                }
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
                Margin = new Thickness(0)
            };
            ring.Foreground = Mint;
            var percent = new TextBlock
            {
                Text = tool.DownloadProgress + "%", Foreground = Mint,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            percentLabels[tool.Key] = percent;
            // 进度环 + 百分比置于左侧固定列，与文件夹图标同一列并套用相同左移偏移，动画不挤压取消胶囊位置。
            var holder = new StackPanel
            {
                Width = 40,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4 - FolderIconOffset, 0, 0, 0)
            };
            holder.Children.Add(ring);
            holder.Children.Add(percent);

            var cancelButton = new Wpf.Ui.Controls.Button
            {
                Width = 112, Height = 38, CornerRadius = new CornerRadius(19),
                Background = Paint("#303D49"), BorderThickness = new Thickness(0),
                Foreground = Paint("#C5D0DC"),
                FontSize = 14, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            };
            var cancelContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cancelContent.Children.Add(new TextBlock { Text = "取消" });
            cancelButton.Content = cancelContent;
            cancelButton.Click += delegate { tool.CancelRequested = true; tool.AbortRequests(); };

            return WrapWithLeftIcon(cancelButton, holder);
        }

        // 待重启：附件已下载落盘，点击后全体刷新一次，重新识别本地新包并变为「打开」。
        private FrameworkElement BuildRestart(ToolInfo tool)
        {
            var button = new Wpf.Ui.Controls.Button
            {
                Width = 112, Height = 38, CornerRadius = new CornerRadius(19),
                Background = Mint, Foreground = Paint("#0F322E"), BorderThickness = new Thickness(0),
                FontSize = 15, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0)
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new SymbolIcon(SymbolRegular.ArrowSync24) { FontSize = 16 });
            content.Children.Add(new TextBlock { Text = "重启", Margin = new Thickness(6, 0, 0, 0) });
            button.Content = content;
            button.Click += delegate
            {
                tool.PendingRestart = false;
                _ = DoRefresh(false);
            };
            return button;
        }

        // 后台内置下载：流式落盘到 Downloads，进度回主线程刷新百分比，完成后恢复「打开」。
        private async void StartDownload(ToolInfo tool)
        {
            if (tool.IsDownloading) return;
            tool.CancelRequested = false;
            tool.IsDownloading = true;
            tool.DownloadProgress = 0;
            RenderGrid();
            try
            {
                await Task.Run(() => ToolCatalog.Download(tool, guestMode, p =>
                {
                    tool.DownloadProgress = p;
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        TextBlock label;
                        if (percentLabels.TryGetValue(tool.Key, out label) && label != null) label.Text = p + "%";
                    }));
                }));
                // 落盘完成后不立即重算本地识别：进入待重启态，按钮转为「重启」，
                // 由用户点击重启后全体刷新一次，再识别新包并变为「打开」。
                if (!verification)
                {
                    tool.PendingRestart = true;
                    tool.SessionDownloaded = true;
                    recordDownloaded?.Invoke(tool);
                }
            }
            catch (OperationCanceledException)
            {
                // 用户主动取消：半成品 .part 已在下载器内清理，此处静默不弹提示。
                tool.PendingRestart = false;
            }
            catch (Exception)
            {
                System.Windows.MessageBox.Show("由于网络原因，请挂载加速器下载", "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            tool.IsDownloading = false;
            guestButton.IsEnabled = !refreshing && !guestLocked;
            RenderGrid();
        }

        private static void LaunchLocal(ToolInfo tool, bool guest)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = tool.OpenExe(guest), UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("无法打开 " + tool.Name + "：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // 在资源管理器中打开该工具所在文件夹，并选中对应的 exe 文件。
        private static void RevealInFolder(ToolInfo tool, bool guest)
        {
            try
            {
                string exe = tool.OpenExe(guest);
                if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return;
                Process.Start("explorer.exe", "/select,\"" + exe + "\"");
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("无法定位 " + tool.Name + "：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void RenderLanguage()
        {
            // 标题与条目为中文，语言切换后续再接。
        }

        // 自检入口：立即进入刷新加载态并后台重检，便于截图核对加载环。
        internal void TriggerRefresh() { refreshTask = DoRefresh(false); }

        // 模板骨架没有额外业务数据需要校验，保留空入口供启动流程调用。
        internal void Verify()
        {
            if (grid.Children.Count != tools.Count + 1 || refreshing || !refreshButton.IsEnabled)
                throw new InvalidOperationException("下载列表或刷新状态异常");
        }
    }
}





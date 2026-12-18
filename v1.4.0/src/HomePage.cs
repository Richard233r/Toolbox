using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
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
                }
                ToolCatalog.RefreshLocal(tool);
            }
            Content = Build();
            _ = CheckRemoteAsync();
        }

        private ScrollViewer Build()
        {
            var panel = new StackPanel { Margin = (Thickness)Application.Current.FindResource("PagePadding") };
            panel.Children.Add(BuildBanner());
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

        // 启动后后台拉取各仓库最新 Release，完成后回主线程刷新卡片。
        private async Task CheckRemoteAsync()
        {
            await Task.Run(delegate
            {
                foreach (var tool in tools) ToolCatalog.CheckRemote(tool);
            });
            if (Application.Current == null) return;
            await Application.Current.Dispatcher.BeginInvoke(new Action(RenderGrid));
        }

        private Border BuildBanner()
        {
            var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0x25, 0x63, 0xEB), 0));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0x7C, 0x3A, 0xED), 1));

            var icon = new SymbolIcon(SymbolRegular.Toolbox24) { FontSize = 32, Foreground = Brushes.White, Margin = new Thickness(0, 0, 20, 0) };
            var title = new TextBlock { Text = "实用工具箱", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 4) };
            var subtitle = new TextBlock { Text = "精选常用小工具，即点即用", FontSize = 12, Foreground = Brushes.White, Opacity = 0.8 };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(title);
            text.Children.Add(subtitle);

            var grid = new Grid { Margin = new Thickness(28, 0, 28, 0), VerticalAlignment = VerticalAlignment.Center };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(icon, 0);
            Grid.SetColumn(text, 1);
            grid.Children.Add(icon);
            grid.Children.Add(text);

            return new Border
            {
                Height = 140,
                CornerRadius = new CornerRadius(16),
                Background = gradient,
                Margin = new Thickness(0, 0, 0, 20),
                Child = grid
            };
        }

        private TextBlock BuildTitle()
        {
            var title = new TextBlock
            {
                Text = "实用工具",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 4, 0, 16)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            return title;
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
                Background = (Brush)Application.Current.FindResource("SolidBackgroundFillColorSecondaryBrush"),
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
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");

            var status = new TextBlock
            {
                Text = StatusText(tool),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            status.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");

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
                Background = (Brush)Application.Current.FindResource("SolidBackgroundFillColorBaseBrush"),
                Child = stack
            };
        }

        private static string StatusText(ToolInfo tool)
        {
            if (tool.LocalExists) return tool.HasRemoteRelease ? "已安装 · 最新 " + tool.LatestTag : "已安装";
            if (tool.HasRemoteRelease) return "最新 " + tool.LatestTag;
            return "暂未发布";
        }

        // 本地有 exe -> 打开；否则远端有 Release -> 下载；都不满足 -> 置灰未发布。
        private Wpf.Ui.Controls.Button BuildActionButton(ToolInfo tool)
        {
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
                button.Click += delegate { LaunchRemote(tool); };
            }
            else
            {
                button.Content = "未发布";
                button.IsEnabled = false;
            }
            return button;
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

        private static void LaunchRemote(ToolInfo tool)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = tool.DownloadUrl, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("无法打开下载链接：\n" + ex.Message, "实用工具箱", System.Windows.MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void RenderLanguage()
        {
            // 标题与条目为中文，语言切换后续再接。
        }

        // 模板骨架没有额外业务数据需要校验，保留空入口供启动流程调用。
        internal void Verify() { }
    }
}

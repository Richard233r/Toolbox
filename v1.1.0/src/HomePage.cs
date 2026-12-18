using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Toolbox
{
    // 主页：顶部圆角头图、分区标题，下方大背景框内每行四个应用小卡片。
    public sealed class HomePage : Page
    {
        private sealed class AppEntry
        {
            public string Name;
            public SymbolRegular Icon;

            public AppEntry(string name, SymbolRegular icon) { Name = name; Icon = icon; }
        }

        // 占位应用条目，后续接入真实工具时在此增删即可。
        private static readonly AppEntry[] Apps =
        {
            new AppEntry("计算器", SymbolRegular.Calculator24),
            new AppEntry("记事本", SymbolRegular.Notebook24),
            new AppEntry("单位转换", SymbolRegular.ArrowSwap24),
            new AppEntry("截图工具", SymbolRegular.Screenshot24),
            new AppEntry("日历", SymbolRegular.Calendar24),
            new AppEntry("时钟", SymbolRegular.Clock24),
            new AppEntry("图片查看", SymbolRegular.Image24),
            new AppEntry("更多工具", SymbolRegular.Wrench24),
        };

        public HomePage()
        {
            Content = Build();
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

        // 长圆角头图：渐变横幅，后续可替换为本地图片。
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

        // 大背景框：承载全部应用卡片网格，每行四个。
        private Border BuildAppBox()
        {
            var grid = new UniformGrid { Columns = 4 };
            foreach (var app in Apps) grid.Children.Add(BuildCard(app));

            return new Border
            {
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(20),
                Background = (Brush)Application.Current.FindResource("SolidBackgroundFillColorSecondaryBrush"),
                Child = grid
            };
        }

        // 小型应用卡片：圆形头像 + 头像下方名称 + 下载按钮。
        private Border BuildCard(AppEntry app)
        {
            var avatar = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = new CornerRadius(32),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = AvatarBackground()
            };
            avatar.Child = new SymbolIcon(app.Icon) { FontSize = 28, Foreground = AccentBrush() };

            var name = new TextBlock
            {
                Text = app.Name,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");

            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 16, 8, 16) };
            stack.Children.Add(avatar);
            stack.Children.Add(name);
            stack.Children.Add(BuildDownloadButton());

            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(8),
                Background = (Brush)Application.Current.FindResource("SolidBackgroundFillColorBaseBrush"),
                Child = stack
            };
        }

        // 下载按钮：暂只做外观，不订阅 Click，跳转功能后续再接。
        private Wpf.Ui.Controls.Button BuildDownloadButton()
        {
            var icon = new SymbolIcon(SymbolRegular.ArrowDownload24) { FontSize = 16 };
            var label = new TextBlock { Text = "下载", Margin = new Thickness(6, 0, 0, 0) };
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(icon);
            content.Children.Add(label);

            return new Wpf.Ui.Controls.Button
            {
                Content = content,
                MinWidth = 96,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
        }

        private static Brush AvatarBackground()
        {
            var accent = (SolidColorBrush)Application.Current.FindResource("SystemAccentColorPrimaryBrush");
            var copy = new SolidColorBrush(accent.Color) { Opacity = 0.15 };
            return copy;
        }

        private static Brush AccentBrush()
        {
            return (Brush)Application.Current.FindResource("SystemAccentColorPrimaryBrush");
        }

        public void RenderLanguage()
        {
            // 标题与条目为中文占位，语言切换后续再接。
        }

        // 模板骨架没有业务数据需要校验，保留空入口供启动流程调用。
        internal void Verify() { }
    }
}

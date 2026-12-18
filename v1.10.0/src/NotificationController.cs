using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;
using Button = Wpf.Ui.Controls.Button;

namespace Toolbox
{
    // 通知面板控制器：把 NotificationCenter 的状态渲染到标题栏铃铛、未读角标与 Flyout 条目面板。
    // 负责铃铛摆动动画、全部已读、收起/恢复自动弹出，以及面板开合与状态中心的同步。
    public sealed class NotificationController
    {
        private readonly NotificationCenter center;
        private readonly Button bellButton;
        private readonly System.Windows.Controls.Grid bellBody;
        private readonly Path bellClapper;
        private readonly Border bellBadge;
        private readonly TextBlock badgeText;
        private readonly Flyout flyout;
        private readonly StackPanel panel;

        private StackPanel itemsPanel;
        private TextBlock emptyHint;
        private Button markAllButton;
        private Button collapseButton;
        private int lastUnread = -1;

        public NotificationController(FluentWindow window, NotificationCenter center)
        {
            this.center = center;
            bellButton = (Button)window.FindName("BellButton");
            bellBody = (System.Windows.Controls.Grid)window.FindName("BellBody");
            bellClapper = (Path)window.FindName("BellClapper");
            bellBadge = (Border)window.FindName("BellBadge");
            badgeText = (TextBlock)window.FindName("BellBadgeText");
            flyout = (Flyout)window.FindName("NotificationFlyout");
            panel = (StackPanel)window.FindName("NotificationPanel");

            bellBody.RenderTransform = new RotateTransform();
            BuildPanel();

            bellButton.Click += (sender, args) => center.ToggleOpen();
            flyout.Closed += (sender, args) => { if (center.IsOpen) center.ClosePanel(); };
            center.Changed += OnChanged;
            OnChanged();
        }

        private void BuildPanel()
        {
            panel.Children.Clear();

            // 头部：左侧标题，右侧「全部已读」与「收起/恢复自动弹出」。
            var head = new Grid { Margin = new Thickness(2, 2, 2, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock { Text = "通知", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            Grid.SetColumn(title, 0);
            head.Children.Add(title);

            markAllButton = new Button
            {
                Content = "全部已读",
                Appearance = ControlAppearance.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 12,
                Margin = new Thickness(0, 0, 6, 0)
            };
            markAllButton.Click += (sender, args) => center.MarkAllRead();
            Grid.SetColumn(markAllButton, 1);
            head.Children.Add(markAllButton);

            collapseButton = new Button
            {
                Content = "收起",
                Appearance = ControlAppearance.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 12
            };
            collapseButton.Click += (sender, args) =>
            {
                if (center.AutoPanelCollapsed) center.RestoreAutoExpand();
                else center.CollapsePanel();
            };
            Grid.SetColumn(collapseButton, 2);
            head.Children.Add(collapseButton);

            panel.Children.Add(head);
            panel.Children.Add(new Separator { Margin = new Thickness(0, 0, 0, 8) });

            var scroll = new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            itemsPanel = new StackPanel();
            scroll.Content = itemsPanel;
            panel.Children.Add(scroll);

            emptyHint = new TextBlock
            {
                Text = "暂无通知",
                FontSize = 12,
                Margin = new Thickness(4, 12, 4, 12),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptyHint.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
            panel.Children.Add(emptyHint);
        }

        private void OnChanged()
        {
            int unread = center.UnreadCount;

            // 角标：未读数为 0 隐藏；超过 9 显示 9+。
            badgeText.Text = unread > 9 ? "9+" : unread.ToString();
            bellBadge.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (unread > lastUnread && unread > 0) SwingBell();
            lastUnread = unread;

            markAllButton.IsEnabled = unread > 0;
            collapseButton.Content = center.AutoPanelCollapsed ? "恢复自动弹出" : "收起";

            flyout.IsOpen = center.IsOpen;
            RebuildItems();
        }

        private void RebuildItems()
        {
            itemsPanel.Children.Clear();
            var items = center.Items;
            emptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (NotificationItem item in items)
                itemsPanel.Children.Add(BuildItem(item));
        }

        // Toast 风格卡片：左侧主题色竖条 + 标题 + 副标题 + 时间，未读带圆点。
        private Border BuildItem(NotificationItem item)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(0)
            };
            card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorSecondaryBrush");
            card.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.2, ShadowDepth = 2, BlurRadius = 12 };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Pixel) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var stripe = new Border { CornerRadius = new CornerRadius(4, 0, 0, 4) };
            stripe.SetResourceReference(Border.BackgroundProperty, "SystemAccentColorPrimaryBrush");
            Grid.SetColumn(stripe, 0);
            grid.Children.Add(stripe);

            var body = new StackPanel { Margin = new Thickness(12, 10, 10, 10) };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            var titleText = new TextBlock { Text = item.Title, FontSize = 13, FontWeight = FontWeights.SemiBold };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            titleRow.Children.Add(titleText);
            if (!item.IsRead)
            {
                var dot = new Ellipse
                {
                    Width = 7,
                    Height = 7,
                    Margin = new Thickness(8, 5, 0, 0),
                    Fill = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"]
                };
                titleRow.Children.Add(dot);
            }
            body.Children.Add(titleRow);

            var detail = new TextBlock { Text = item.Detail, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            body.Children.Add(detail);

            var time = new TextBlock { Text = item.Time, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
            time.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
            body.Children.Add(time);

            Grid.SetColumn(body, 1);
            grid.Children.Add(body);

            card.Child = grid;
            return card;
        }

        // 铃铛摆动：主体按 [0,18,-15,11,-7,3,0] 度回弹，锤舌反向联动。
        private void SwingBell()
        {
            var bodyRotate = (RotateTransform)bellBody.RenderTransform;
            double[] degrees = { 0, 18, -15, 11, -7, 3, 0 };

            var bodyAnim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(760) };
            var clapperAnim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(760) };
            for (int i = 0; i < degrees.Length; i++)
            {
                KeyTime key = KeyTime.FromPercent(i / (double)(degrees.Length - 1));
                bodyAnim.KeyFrames.Add(new LinearDoubleKeyFrame(degrees[i], key));
                clapperAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-degrees[i] * 1.4, key));
            }
            bodyRotate.BeginAnimation(RotateTransform.AngleProperty, bodyAnim);

            if (bellClapper.RenderTransform is not RotateTransform clapperRotate)
            {
                clapperRotate = new RotateTransform { CenterX = 12, CenterY = 20.5 };
                bellClapper.RenderTransform = clapperRotate;
            }
            clapperRotate.BeginAnimation(RotateTransform.AngleProperty, clapperAnim);
        }
    }
}

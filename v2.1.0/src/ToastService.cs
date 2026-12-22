using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Toolbox
{
    // ElementUI 风格轻量 toast：顶部居中弹出，自动淡出，不使用模态弹窗，不拦截界面操作。
    public static class ToastService
    {
        private const double FadeInMs = 180;
        private const double HoldMs = 2200;
        private const double FadeOutMs = 220;

        public static void Show(Window owner, string message)
        {
            if (owner == null || string.IsNullOrWhiteSpace(message)) return;
            if (!owner.Dispatcher.CheckAccess())
            {
                owner.Dispatcher.BeginInvoke(new Action(() => Show(owner, message)));
                return;
            }

            var host = owner.FindName("ToastHost") as Grid;
            if (host == null) return;

            // 容器纵向堆叠多条 toast。
            StackPanel stack = null;
            foreach (var child in host.Children)
            {
                if (child is StackPanel p) { stack = p; break; }
            }
            if (stack == null)
            {
                stack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
                host.Children.Add(stack);
            }

            var icon = new SymbolIcon(SymbolRegular.Info24) { FontSize = 16, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xD8, 0xCB)) };
            var label = new TextBlock
            {
                Text = message,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF8, 0xFC)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(icon);
            content.Children.Add(label);

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0x26, 0x30, 0x3A)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x47, 0x54)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 10, 16, 10),
                Child = content,
                Opacity = 0,
                Margin = new Thickness(0, 6, 0, 0)
            };
            stack.Children.Add(card);

            // 先淡入；淡入完成后再注册淡出，避免两个动画争用同一个 Opacity 属性导致淡入被覆盖、Opacity 停在 0。
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(FadeInMs));
            fadeIn.Completed += delegate
            {
                card.BeginAnimation(UIElement.OpacityProperty, null);
                card.Opacity = 1;

                var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(FadeOutMs))
                {
                    BeginTime = TimeSpan.FromMilliseconds(HoldMs)
                };
                fadeOut.Completed += delegate
                {
                    stack.Children.Remove(card);
                    card.BeginAnimation(UIElement.OpacityProperty, null);
                };
                card.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            };
            card.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        }
    }
}

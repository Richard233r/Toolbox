using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Toolbox
{
    // Same changelog window composition as the translation toolbox: FluentWindow, TitleBar,
    // scrolling stack of CardExpander entries.
    public static class ChangelogDialog
    {
        private static string language = "zh-CN";
        private static string L(string zh, string en) { return language == "en-US" ? en : zh; }

        // Author details shown on the about page; the address opens in the default browser.
        internal const string AuthorName = "Richard阿辰";
        internal const string BilibiliUrl = "https://space.bilibili.com/17479419";
        internal const string CopyrightNotice = "本作归属 Richard阿辰，最终解释权归作者所有，任何人不得随意修改、转发或魔改。";
        internal static Hyperlink AuthorLink { get; private set; }

        private static TextBlock Text(string value, bool secondary = false)
        {
            var label = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "TextFillColorTertiaryBrush" : "TextFillColorPrimaryBrush");
            if (secondary) label.FontSize = 12;
            return label;
        }
        private static void AddCard(StackPanel parent, string titleText, string detail, bool expanded, SymbolRegular icon, params string[] changes)
        {
            var header = new StackPanel();
            var title = Text(titleText);
            title.FontWeight = FontWeights.SemiBold;
            header.Children.Add(title);
            header.Children.Add(Text(detail, true));
            var body = new StackPanel();
            foreach (string change in changes)
            {
                var item = Text("•  " + change);
                item.Margin = new Thickness(16, 8, 18, 4);
                body.Children.Add(item);
            }
            var card = new CardExpander
            {
                Header = header,
                Icon = new SymbolIcon(icon),
                Content = body,
                ContentPadding = new Thickness(0, 4, 0, 12),
                Margin = new Thickness(0, 0, 0, 10),
                IsExpanded = expanded
            };
            parent.Children.Add(card);
        }
        // Same expander shell as AddCard, but the body is a custom element (used for the author link).
        private static void AddCardContent(StackPanel parent, string titleText, string detail, bool expanded, SymbolRegular icon, UIElement content)
        {
            var header = new StackPanel();
            var title = Text(titleText);
            title.FontWeight = FontWeights.SemiBold;
            header.Children.Add(title);
            header.Children.Add(Text(detail, true));
            var card = new CardExpander
            {
                Header = header,
                Icon = new SymbolIcon(icon),
                Content = content,
                ContentPadding = new Thickness(0, 4, 0, 12),
                Margin = new Thickness(0, 0, 0, 10),
                IsExpanded = expanded
            };
            parent.Children.Add(card);
        }
        private static void OpenAuthorLink(object sender, RequestNavigateEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
            e.Handled = true;
        }
        private static void AddAuthorCard(StackPanel parent)
        {
            var body = new StackPanel();
            var author = Text(L("作者 ID：" + AuthorName, "Author ID: " + AuthorName));
            author.FontSize = 13;
            author.Margin = new Thickness(16, 8, 18, 4);
            body.Children.Add(author);
            // The page itself carries only the link text; the address is in the tooltip.
            var account = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(16, 4, 18, 4) };
            account.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            account.Inlines.Add(new Run(L("哔哩哔哩：", "Bilibili: ")));
            AuthorLink = new Hyperlink(new Run(L("点我前往关注", "Follow me on Bilibili")))
            {
                NavigateUri = new Uri(BilibiliUrl),
                ToolTip = BilibiliUrl,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            AuthorLink.RequestNavigate += OpenAuthorLink;
            account.Inlines.Add(AuthorLink);
            body.Children.Add(account);
            var hint = Text(L("点击链接会用默认浏览器打开主页。", "The link opens the page in your default browser."), true);
            hint.Margin = new Thickness(16, 4, 18, 4);
            body.Children.Add(hint);
            AddCardContent(parent, L("作者资料", "Author"), L("制作与维护", "Made and maintained by"), true, SymbolRegular.Person24, body);
        }
        private static void AddEntry(StackPanel parent, string version, string date, bool current, params string[] changes)
        {
            AddCard(parent, version + (current ? L(" · 本次更新", " · Current release") : ""), date, current,
                current ? SymbolRegular.ArrowDownload24 : SymbolRegular.History24, changes);
        }

        public static FluentWindow Create(Window owner, string uiLanguage)
        {
            language = uiLanguage == "en-US" ? "en-US" : "zh-CN";
            var dialog = new FluentWindow
            {
                Title = L("更新日志", "Changelog"),
                Width = 560,
                Height = 440,
                MinWidth = 450,
                MinHeight = 330,
                Owner = owner,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ExtendsContentIntoTitleBar = true,
                WindowBackdropType = WindowBackdropType.None
            };
            dialog.SetResourceReference(Control.FontFamilyProperty, "TextThemeFontFamily");
            dialog.SetResourceReference(Control.ForegroundProperty, "TextFillColorPrimaryBrush");
            dialog.SetResourceReference(Control.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var titleBar = new TitleBar { Title = dialog.Title };
            grid.Children.Add(titleBar);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly };
            Grid.SetRow(scroll, 1);
            var panel = new StackPanel { Margin = new Thickness(24, 16, 24, 24) };
            var intro = Text(L("查看本次更新内容及之前版本的改动。", "Review this release and earlier changes."), true);
            intro.Margin = new Thickness(0, 0, 0, 16);
            panel.Children.Add(intro);
            AddEntry(panel, "v" + AppVersion.Number, "2026-12-24", true,
                L("版本概览：地球末日存档工具箱本地识别新增额外工程目录扫描，自动从 D 盘工程目录取最新成品，不再只认旧默认路径。", "Release overview: the Earth Day toolbox now scans an extra project output folder for the newest local build, so it no longer relies only on the old hardcoded default path."));
            AddEntry(panel, "v2.2.0", "2026-12-24", false,
                L("版本概览：主页新增「地球末日存档工具箱」私有入口，接入 LdoeSaveToolbox 仓库；跟随现有凭据守卫，本机无凭据被强制游客时按私有工具置灰，设置页可覆盖其本地程序路径。", "Release overview: adds a private Earth Day toolbox entry pointing to the LdoeSaveToolbox repo; it follows the existing credential guard, so in forced guest view it is greyed out like a private tool, and its local path can be overridden in settings."));
            AddEntry(panel, "v2.1.0", "2026-12-22", false,
                L("版本概览：全局刷新新增凭据监测，本机读不到本人 GitHub 凭据时自动进入游客视图并锁定本人主视图，切换按钮置灰、不可切回；本机有凭据时解除锁定。", "Release overview: the global refresh now checks local credentials; when no personal GitHub credential is found, the app enters the guest view and locks the personal main view, disabling the toggle so it cannot switch back; a present credential unlocks it."));
            AddEntry(panel, "v2.0.15", "2026-12-20", false,
                L("版本概览：恢复设置页的「添加到开始菜单」条目，快捷方式改用 Shell32 的 ShellLink COM 创建；自身更新完成后继续询问是否添加开始菜单。", "Release overview: restores the Add to Start menu entry on the settings page; the shortcut is created through Shell32's ShellLink COM, and self-upgrade still asks whether to add a Start menu shortcut."));
            AddEntry(panel, "v2.0.11", "2026-12-20", false,
                L("版本概览：修复下载点击「取消」后不能立即中断的问题；取消时主动中止阻塞中的网络请求，卡在响应/读取阶段的线程立刻退出并清理半成品临时文件，不再等待超时才恢复。", "Release overview: fixes the download cancel button not stopping right away; cancel now aborts the blocked network request so the thread waiting on response or read exits immediately and the partial temp file is cleaned up, instead of waiting for a timeout."));
            AddEntry(panel, "v2.0.10", "2026-12-20", false,
                L("版本概览：刷新判定以各仓库云端最新 Release 为准；本机在默认路径、下载目录与全盘扫描候选中取版本号最新的成品与之比较，硬编码的旧默认路径不再锁死本机更新版，版本相同按修改时间取最新。", "Release overview: refresh compares each tool against the latest cloud release; locally the newest build across the default path, Downloads and global scan wins by version, so an outdated hardcoded default path no longer pins a newer local build, and ties break by write time."));
            AddEntry(panel, "v2.0.3", "2026-12-20", false,
                L("刷新后若本地版本与云端不一致，原「打开」按钮变为「更新」；铃铛推送发现新版本通知。手动刷新且无更新时，弹窗提示「当前本地已和云端版本一致」。", "After refresh, when the local build differs from the cloud release, the Open button turns into Update; the bell shows a new-version notification. A manual refresh with no update shows a prompt that local and cloud versions are in sync."));
            AddEntry(panel, "v2.0.2", "2026-12-20", false,
                L("修正「UI模板」本地识别误取历史旧版本，改为优先匹配仓库最新 Release 对应的本地成品；默认路径指向 v2.0.1，关键词兼容中英文文件名。", "Fixes the UI Template local detection that picked an old historical build; it now prefers the local package matching the latest repository release, defaults to v2.0.1, and matches both English and Chinese file names."));
            AddEntry(panel, "v2.0.1", "2026-12-20", false,
                L("已安装工具的「打开」按钮左侧新增文件夹图标按钮，点击即在资源管理器中打开该工具所在文件夹并选中对应 exe。", "A folder icon button is added next to the Open button for installed tools; clicking it opens the tool's folder in Explorer with the exe selected."));
            AddEntry(panel, "v2.0.0", "2026-12-18", false,
                L("主页改为深色工具列表，六个工具按行排列，右侧统一显示下载、进度或打开。", "The new dark download list puts actions and progress on the right."),
                L("刷新、游客视图、通知和设置移至顶部。在设置页点击房子图标返回。", "Refresh, guest view, notifications and settings are in the header. Select Home to return."));
            AddEntry(panel, "v1.11.0", "2026-12-18", false,
                L("版本概览：主页标题行新增眼睛按钮，可切换「游客视图」，模拟一台全新电脑、无本机凭据与已装成品时这套工具箱的实际界面。", "Release overview: an eye button is added to the home title row to toggle a guest view that previews how the toolbox appears on a brand-new computer without local credentials or installed builds."),
                L("游客视图下本机成品一律视为未安装；私有仓库（翻译工具箱）匿名访问不可用、直接置灰，公开仓库仍按最新 Release 显示可下载；切换仅为预览，不写入配置。", "In guest view all local builds are treated as uninstalled; the private repo (translation toolbox) is anonymous-inaccessible and shown greyed out, while public repos still show the latest release for download; the toggle is a preview only and is not persisted to settings."));
            AddEntry(panel, "v1.10.0", "2026-12-18", false,
                L("版本概览：主页新增「万物工厂存档管理器」入口，接入 FakutoriSaveManager 仓库最新 Release；本地未安装时可在软件内下载，设置页可覆盖其本地程序路径。", "Release overview: a Save Manager entry is added to the home page, pointing to the latest FakutoriSaveManager release; it can be downloaded in-app when not installed locally, and its local path can be overridden in settings."),
                L("设置页工具本地路径区块同步追加存档管理器一行，卡片沿用其自带 ico 头像。", "The tool-location section in settings adds a matching Save Manager row; the card uses its own icon."));
            AddEntry(panel, "v1.9.0", "2026-12-17", false,
                L("版本概览：本地查找新增方式2：自定义路径、默认路径与 Downloads 附件名路径都找不到时，自动在用户主目录递归搜索同名家族 exe，按文件名版本号取最新成品。", "Release overview: a second local lookup is added: when the custom, default and Downloads asset paths are all missing, the app recursively searches the user profile for matching family exes and picks the newest one by filename version."),
                L("搜索跳过 AppData、源码 bin、work 临时验证等开发中间目录；扫描在后台刷新内完成，命中后自动作为启动目标。", "The search skips dev intermediate folders such as AppData, source bins and work verification dirs; it runs during the background refresh, and a hit becomes the launch target."));
            AddEntry(panel, "v1.8.0", "2026-12-15", false,
                L("版本概览：按 UI-Template v2.0.0 原型重构整套界面，左侧改为悬浮图标栏（主页置顶、设置置底，激活高亮并带点击波纹），右侧为居中玻璃卡片，深色舞台叠加径向光斑。", "Release overview: the interface is rebuilt on the UI-Template v2.0.0 prototype: a floating icon rail on the left (home on top, settings at bottom, active highlight and click ripple) and a centered glass panel card on the right, with radial glow on a dark stage."),
                L("页面宿主改为 Frame，切换带淡入上移过渡；头部新增实时时钟与通知铃；设置页开关改为自制胶囊样式；主页保留五工具卡片墙。", "The page host is now a Frame with a fade-and-rise entrance; the header adds a live clock and notification bell; settings switches use a custom capsule style; the five-tool card wall is kept on home."));
            AddEntry(panel, "v1.7.0", "2026-12-15", false,
                L("版本概览：下载改为软件内进行，不再跳转浏览器；下载中以圆环加百分比展示进度，完成后自动切换为「打开」。", "Release overview: downloads now run inside the app instead of opening a browser; a progress ring with percentage shows the download, and the button switches to Open when done."),
                L("已下载到 Downloads 目录的工具刷新后可正确识别为已安装；附件先写临时文件，完成后再改名落盘。", "Tools already downloaded to the Downloads folder are recognized as installed after refresh; the asset writes to a temp file first and is renamed once complete."));
            AddEntry(panel, "v1.6.1", "2026-12-15", false,
                L("版本概览：修复各工具 Release 附件下载地址解析失败的问题，下载按钮现在可正常打开对应程序链接。", "Release overview: fixes the failed parsing of Release asset download URLs; the Download button now opens the correct program link."),
                L("此前附件链接因集合类型判断不匹配被整段跳过，导致下载地址为空、点击提示无法打开链接。", "The asset links were skipped entirely due to a collection type mismatch, leaving the download URL empty and causing the open-link failure."));
            AddEntry(panel, "v1.6.0", "2026-12-15", false,
                L("版本概览：主页新增「UI模板」入口，沿用其自带 ico 头像并定位 UI-Template 仓库最新 Release v2.0.0。", "Release overview: a UI Template entry is added to the home page with its own icon, pointing to the latest UI-Template release v2.0.0."),
                L("本地未安装时显示「下载」；设置页可覆盖其本地程序路径。", "It shows Download when not installed locally; its local path can be overridden in settings."));
            AddEntry(panel, "v1.5.1", "2026-12-15", false,
                L("版本概览：修正万物工厂工具箱默认打开路径，由旧版 v4 指向本机最新的 v10 成品。", "Release overview: the default path of the Factory toolbox is fixed, pointing to the latest local v10 build instead of the old v4."),
                L("万物工厂暂无云端仓库，仍按本地是否存在程序判断「打开」状态；设置页可继续覆盖本地程序路径。", "The Factory toolbox has no cloud repository yet, so the Open state still depends on the local executable; the local path can still be overridden in settings."));
            AddEntry(panel, "v1.5.0", "2026-12-15", false,
                L("版本概览：主页「实用工具」标题行最右侧新增刷新按钮，点击后重新检测各工具本地状态与仓库最新版本。", "Release overview: a refresh button is added at the right of the title row; clicking it re-checks each tool's local state and latest repository release."),
                L("刷新期间四个工具的按钮位置替换为圆环加载动画，刷新图标同步旋转；检索完成后自动恢复打开/下载三态。", "While refreshing, the four tool buttons are replaced by progress rings and the refresh icon spins; the Open/Download states return once the check finishes."));
            AddEntry(panel, "v1.4.0", "2026-12-14", false,
                L("版本概览：主页新增物品查看器入口，沿用其自带 ico 头像并定位 SOTFItemsItools 仓库最新 Release。", "Release overview: an Item Viewer entry is added to the home page with its own icon, pointing to the latest SOTFItemsItools release."),
                L("本地已安装的物品查看器显示「打开」；未安装且有 Release 时显示「下载」；设置页可覆盖其本地程序路径。", "The installed Item Viewer shows Open; otherwise it shows Download when a release exists; its local path can be overridden in settings."));
            AddEntry(panel, "v1.3.0", "2026-12-14", false,
                L("版本概览：主页卡片改用各工具自带 ico 头像，接入仓库最新 Release 定位，启动时后台检查最新版本号。", "Release overview: cards use each tool's own icon, point to the latest repository release, and check the newest version in the background on startup."),
                L("本地已安装的工具显示「打开」；未安装且有 Release 时显示「下载」；都不满足则按钮置灰。设置页可覆盖各工具的本地程序路径。", "Installed tools show Open; those without a local copy but with a release show Download; otherwise the button is disabled. The settings page can override each tool's local executable path."));
            AddEntry(panel, "v1.2.0", "2026-12-14", false,
                L("版本概览：去除主页原有占位工具条目，接入翻译工具箱、万物工厂工具箱、雾锁王国工具箱三个工具入口。", "Release overview: the previous placeholder apps are removed and three tool entries are added: the translation toolbox, the factory toolbox and the Enshrouded toolbox."),
                L("每个工具卡片包含圆形头像、工具名称与下载按钮；下载按钮暂为占位样式，尚未接入跳转。", "Each tool card shows a circular avatar, the tool name and a download button; the button is a placeholder for now, with no navigation wired up."));
            AddEntry(panel, "v1.1.0", "2026-12-14", false,
                L("版本概览：主页新增圆角头图、标题「实用工具」与应用卡片网格，每行展示四个应用。", "Release overview: the home page adds a rounded banner, the \"实用工具\" title and an app card grid with four apps per row."),
                L("每个应用卡片包含圆形头像、应用名称与下载按钮；下载按钮暂为占位样式，尚未接入跳转。", "Each app card shows a circular avatar, the app name and a download button; the button is a placeholder for now, with no navigation wired up."));
            AddEntry(panel, "v1.0.0", "2026-12-14", false,
                L("版本概览：实用工具箱初始版本，WPF + .NET Framework 4.8，Fluent 深色界面骨架。", "Release overview: initial release of the toolbox, a WPF + .NET Framework 4.8 Fluent dark skeleton."),
                L("侧栏固定展开，包含主页与设置入口；设置页提供界面语言、背景图片、退出托盘等基础选项。", "The sidebar stays fixed expanded with Home and Settings entries; the settings page offers UI language, background image and tray options."));
            scroll.Content = panel;
            grid.Children.Add(scroll);
            dialog.Content = grid;
            return dialog;
        }

        public static FluentWindow CreateAbout(Window owner, string uiLanguage)
        {
            // Reuse the changelog's exact FluentWindow, TitleBar, ScrollViewer and card composition.
            var dialog = Create(owner, uiLanguage);
            dialog.Title = L("关于实用工具箱", "About Toolbox");
            var grid = (Grid)dialog.Content;
            ((TitleBar)grid.Children[0]).Title = dialog.Title;
            var scroll = (ScrollViewer)grid.Children[1];
            var panel = (StackPanel)scroll.Content;
            panel.Children.Clear();
            var intro = Text(L("查看实用工具箱的版本、项目概况与界面说明。", "Version, overview and interface notes."), true);
            intro.Margin = new Thickness(0, 0, 0, 16);
            panel.Children.Add(intro);
            AddAuthorCard(panel);
            AddCard(panel, L("版权归属", "Copyright"), L("归属作者所有", "All rights reserved by the author"), true, SymbolRegular.Shield24,
                L("本作归属 " + AuthorName + "，最终解释权归作者所有。", "This work belongs to " + AuthorName + "; the author holds the final right of interpretation."),
                L("任何人不得随意修改、转发或魔改本作及其衍生版本。", "No one may modify, redistribute or rework this work or its derivatives without permission."),
                L("转载、引用或二次分发请先征得作者同意，并保留作者署名与来源。", "Quoting or redistributing requires the author's consent, with the author credit and source kept."),
                L("作者主页：哔哩哔哩 " + BilibiliUrl, "Author page: Bilibili " + BilibiliUrl));
            AddCard(panel, AppVersion.Label(language), L("项目概况", "Overview"), false, SymbolRegular.AppGeneric24,
                L("独立实用工具箱，界面使用 Fluent 深色风格。", "A standalone toolbox with a Fluent dark interface."),
                L("侧边栏包含主页与设置两个入口。", "The sidebar contains the home page and settings entries."),
                L("默认页为静态占位，不内置任何业务数据或表格，可在此扩展自己的内容。", "The default page is a static placeholder with no embedded business data or table; extend your own content here."));
            AddCard(panel, L("界面来源与许可", "Interface and licenses"), L("控件与字体", "Controls and fonts"), false, SymbolRegular.LockClosed24,
                L("使用 WPF-UI 4.3.0 控件、Fluent 图标与侧栏选中动画。", "Uses WPF-UI 4.3.0 controls, Fluent icons and the sidebar selection animation."),
                L("WPF-UI 遵循 MIT 许可；MiSans 字体版权归北京小米移动软件有限公司所有。", "WPF-UI follows the MIT license; the MiSans font is copyright Beijing Xiaomi Mobile Software Co., Ltd."),
                L("运行需要 Windows .NET Framework 4.8。", "Requires Windows .NET Framework 4.8."));
            return dialog;
        }

        public static void Show(Window owner, string uiLanguage) { Create(owner, uiLanguage).ShowDialog(); }
        public static void ShowAbout(Window owner, string uiLanguage) { CreateAbout(owner, uiLanguage).ShowDialog(); }
    }
}



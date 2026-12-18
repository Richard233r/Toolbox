# 实用工具箱（Toolbox）

WPF + .NET Framework 4.8 界面骨架，Fluent 深色风格，不内置任何业务数据或功能。侧栏固定展开，只有“主页”和底部的“设置”两个入口。版本号见 `version.txt`，同时显示在窗口标题、关于窗口与更新日志里；代码内部命名与配置目录均为标识（Toolbox）。

## 保留的界面

- **窗口外壳**：FluentWindow、标题栏、应用图标、MiSans 字体与侧栏选中指示条滑动动画；背景为实心深色，关闭 Mica/Acrylic 窗口材料，失去焦点时不会再蒙一层灰色。
- **侧边栏**：固定展开，不提供收起按钮，窗口变窄也不会自动收起；第一项为“主页”（Fluent 房子图标），底部为“设置”。
- **默认主页**：内容区完全留空，不放搜索框、卡片、文字、按钮或任何业务控件，供后续自行扩展。
- **通知铃**：标题栏右侧铃铛带未读数角标，面板支持自动展开、收起记忆、手动开合与「全部已读」；作为空态框架保留，未内置产生通知的触发按钮，可自行接入通知来源。
- **设置页**：仅保留界面语言、主窗口背景、退出到系统托盘、更新日志和关于五张卡片。背景图片一栏只显示文件名（路径、盘符、文件夹一律不显示）。网络与代理分类及其全部功能、存储空间卡片均不存在于本版。
- **更新日志**：独立窗口，卡片式可展开布局；不再提供检查更新入口。
- **关于**：作者资料卡片（Richard阿辰，哔哩哔哩“点我前往关注”链接）、版权归属卡片、项目概况与界面许可说明。

## 目录结构

```
assets/      MiSans 字体、AppIcon.ico 软件图标
bin/         构建产物 实用工具箱.exe
lib/         内嵌的依赖库
licenses/    第三方依赖与字体声明
src/         全部 C# 与 XAML 源码
tools/roslyn Roslyn 编译器（本地离线编译）
work/        编译期生成的资源包
```

## 源码说明

- `src/App.cs`：窗口启动、导航装配、语言切换与自动验证。
- `src/HomePage.cs`：默认空白占位页（内容区留空，无控件与文案）。
- `src/NotificationCenter.cs`：通知条目、未读数、面板开合与收起记忆状态。
- `src/NotificationController.cs`：铃铛角标、摆动动画、通知 Flyout 面板与头部按钮。
- `src/SettingsController.cs`：设置读写、背景图片、托盘、设置页滚动。
- `src/SettingsRendering.cs`：设置页的五张卡片。
- `src/ChangelogDialog.cs`：更新日志与关于窗口。
- `src/AnimatedNavigationSelectionIndicatorBehavior.cs`：侧栏选中指示条滑动动画。
- `src/MainWindow.xaml`、`src/Resources.xaml`、`src/Pages/CommonSettingsPage.xaml`：窗口、主题资源与设置页容器。

## 运行与交付

运行 `bin/实用工具箱.exe`，或双击 `Run.cmd`。界面库、依赖和字体全部嵌入同一个 EXE，运行不需要同目录 DLL、配置、字体或源码。需要 Windows 自带的 .NET Framework 4.8。

设置保存在 `%LOCALAPPDATA%/Toolbox/settings.xml`。背景图片保留在原路径，解码后释放文件。托盘默认关闭；启用后右键图标退出，双击恢复窗口。

## 构建

运行 `Build.cmd` 或 `Build.ps1`。所需 Roslyn 编译器和引用库都在本地 `tools/`、`lib/`，不需要联网。`Build.ps1 -Verify` 会加载真实窗口、切换页面、检查设置读写、语言、字体、背景文件释放、托盘初始化、侧栏固定展开、设置页滚动与滚轮、默认页空白、窗口背景为实心、更新日志窗口，并生成检查报告与预览图片到 `bin/`。

### 版本与打包

版本号采用语义化三段「主.次.修订」（如 `1.1.0`）：功能更新递增次版本，小修改/修复递增修订号。打包命令：

```
pwsh -File Build.ps1 -Verify -Package
# 需递增版本时：-Bump（修订号 +1）；-Bump -BumpKind minor（次版本 +1）
```

- `version.txt` 保存当前版本，`Build.ps1` 每次构建把它写入 `src/Version.g.cs`，程序集版本、窗口标题、关于与更新日志都读这个常量。
- `-Package` 产出一个版本文件夹 `实用工具箱-v<版本>/`，内部分两个子文件夹：`exe/`（成品 `实用工具箱-v<版本>.exe` 与 `使用说明.txt`，双击即用，不依赖同目录文件）和 `源码/`（工程源码、内嵌依赖与本地编译器，不含构建产物）。
- 可用环境变量 `TOOLBOX_PACKAGE_DIR` 指定打包输出目录。

验证模式使用独立临时配置，不更改用户现有设置。报告和预览不是交付文件。

## 作者

Richard阿辰 · 哔哩哔哩主页 <https://space.bilibili.com/17479419>（关于窗口内以“点我前往关注”链接呈现）。

## 版权归属

本作归属 Richard阿辰，最终解释权归作者所有。任何人不得随意修改、转发或魔改本作及其衍生版本；转载、引用或二次分发请先征得作者同意，并保留作者署名与来源。同一段声明写在关于窗口的“版权归属”卡片、EXE 文件属性与独立版使用说明中。

## 许可

WPF-UI 及其依赖遵循各自的开源许可，声明见 `licenses/`。MiSans 字体版权归北京小米移动软件有限公司所有。铃铛几何与摆动动画参考 ui-moments 画廊（MIT 许可），声明见 `licenses/UiMoments-notices.txt`。

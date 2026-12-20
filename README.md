# 实用工具箱 · 布局源码（layout-source）

本分支归档布局版源码快照，当前归档版本 **v2.0.1**。布局版采用深色列表布局、薄荷绿色下载按钮，更换 Microsoft Fluent 风格工具箱图标（多尺寸 ICO），保留下载、打开、进度显示、刷新、游客视图与设置功能，不含分类、收藏与搜索。已安装工具的「打开」按钮左侧提供文件夹按钮，可在资源管理器中定位对应 exe。

## 目录结构

`
v2.0.1/
  src/        C# 源码
  assets/     图标与内嵌字体
  lib/        内嵌界面库等依赖
  licenses/   第三方许可
  Build.cmd / Build.ps1 / Run.cmd
  README.md
  version.txt
`

## 构建说明

- 目标框架：.NET Framework 4.8，C# 编译器（Roslyn/csc）。
- 编译器工具链（tools/roslyn）不纳入本仓库，构建时需自备对应 csc。
- 布局版成品 EXE 见 layout 分支，普通版源码见 source 分支。

## 版权

本作归属 Richard阿辰，最终解释权归作者所有，任何人不得随意修改、转发或魔改。
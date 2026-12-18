# 实用工具箱 · 源码归档（source）

本分支归档历代普通版源码快照，目录名即版本号，各目录内含该版本的工程源码、内嵌依赖与构建脚本。

## 目录结构

```
v1.13.0/
  src/        C# 源码
  assets/     图标与内嵌字体
  lib/        内嵌界面库等依赖
  licenses/   第三方许可
  Build.cmd / Build.ps1 / Run.cmd
  README.md
  version.txt
```

## 构建说明

- 目标框架：.NET Framework 4.8，C# 编译器（Roslyn/csc）。
- 编译器工具链（tools/roslyn）不纳入本仓库，构建时需自备对应 csc。
- 成品 EXE 见 `main` 分支，历代成品附件见对应 Release。

## 版权

本作归属 Richard阿辰，最终解释权归作者所有，任何人不得随意修改、转发或魔改。

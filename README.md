# Rider

使用 Avalonia 与 TKCode.Arc 构建的 Rider 桌面应用。

## 构建与运行

需要 .NET 11 SDK(见 `global.json`)。TKCode.Arc 以 git 子模块引入,克隆时要带上它:

```bash
git clone --recurse-submodules <repo>              # 或克隆后执行 git submodule update --init
dotnet run --project Rider                          # 调试运行
dotnet build Rider/Rider.csproj                     # 只构建 app 及其依赖到的 Arc 项目(net11.0)
dotnet publish -c Release Rider/Rider.csproj        # 发布(Release 配置开启 NativeAOT)
```

主要依赖:Avalonia 12.2.1、CommunityToolkit.Mvvm,版本集中定义在 `Directory.Packages.props`。

`Rider.slnx` 只列出 `Rider` 项目。若 IDE 未还原 `TKCode.Arc.Blocks.*`、`TKCode.Arc.Monarch` 等传递引用的
项目并报 `NETSDK1004: Assets file ... not found`,先在终端运行 `dotnet restore Rider/Rider.csproj`。

### TKCode.Arc 源码依赖(仓库根目录的 `TKCode.Arc/`,与 `Rider/` 平级)

TKCode.Arc 不走 NuGet:与 `Rider/` 平级的 `TKCode.Arc/` 是它的 fork 子模块,版本以主仓库记录的提交为准,
`Rider/Rider.csproj` 直接引用其中的项目。本项目的编辑器定制改在 fork 里,上游有对应的公开接口后可以撤回:

- 编辑器 typeface 跟随 `FontWeight` / `FontStyle`(`CodeEditorView.UpdateFont`,正文、行号、小地图、
  补全列表与内联建议一致);上游只画 Regular
- Arc 的项目互相以 ProjectReference 相连,所以用到的五个包(TKCode.Arc、Blocks、Editor.Controls、Fonts、
  Icons.Lucide)必须一起从源码引用,与 NuGet 包混用会得到两份同名程序集
- NuGet 包随 buildTransitive 目标分发的两个源码生成器(Foundation 的主题 / 本地化目录生成器、Lucide 的
  图标裁剪生成器)在 `Rider.csproj` 里手动接成 analyzer,并导入各自的 buildTransitive 目标

同步上游时在子模块里取新的提交(或把定制的提交变基过去),再在主仓库提交新的子模块指针。

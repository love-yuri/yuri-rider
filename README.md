# Yuri.Rider

使用 Avalonia 与 TKCode.Arc 构建的桌面代码编辑器:打开项目、浏览文件、编辑代码,并由 C# 语言服务器提供
诊断与语义高亮。外观、语言、编辑器偏好与窗口布局都会记住,下次启动恢复。

## 已完成功能

### 项目与资源管理器

- 打开解决方案(`.sln` / `.slnx`)或文件夹;最近项目在首页与项目页可直接打开
- 文件树:按文件类型的图标,自动跳过隐藏目录与构建输出(`bin`、`obj`),不跟随符号链接
- 打开工程后默认展开一层目录,直接看到第一层的文件与文件夹
- 标题栏的「展开全部 / 收起全部」按钮,批量展开与收起瞬间完成
- 展开动画约 0.3 秒(行高 0.25 秒弹簧 + 15ms 短错开,见 `Yuri.Rider/Controls`):不瞬闪,也不拖沓
- 选中文件在编辑器中打开;文件夹点按展开或收起
- 资源管理器有两种视图,在面板标题下分段切换,默认「解决方案」:只列出 sln / slnx 里的项目(按解决方案中的
  顺序),项目节点下先放项目文件,再放项目目录里的内容;项目内外命中 `.gitignore` 的文件和目录都不显示(规则从
  仓库根目录读到各级子目录,含 `.git/info/exclude`,与 git 的判断一致),解决方案目录里不属于任何项目的内容也
  不显示。「文件」则是根目录下的全部内容。只有一个项目的解决方案直接显示该项目;打开的文件夹里找不到解决方案
  时只有「文件」视图。**已知限制**:不读 git 的全局忽略文件(core.excludesFile);已被 git 跟踪的文件若命中
  忽略规则也会被隐藏
- XAML 与代码隐藏文件在文件树里关联:`MainWindow.axaml.cs` 嵌套在 `MainWindow.axaml` 节点下,和 Rider 的
  资源管理器一样,不再单独占一行;点 XAML 节点会打开它并展开 / 收起其下的代码文件

### 代码编辑器

- 多标签编辑,标签可关闭;有未保存更改时关闭会询问(保存 / 丢弃 / 取消)
- Monaco 引擎:语法高亮(89 种语言)、撤销 / 重做、查找替换、代码折叠、多光标、括号匹配、缩进参考线、粘性滚动
- C# 语言服务器(csharp-ls,命令可配置,亦可换用 OmniSharp):诊断波浪线、补全、悬停、跳转定义 / 引用、
  重命名、代码操作、参数提示、内联提示等,以服务器实际提供的为准
- 语义高亮:类型、方法、字段、参数、命名空间等按 VS Code Light+ / Dark+ 调色板着色(需语言服务器连接)
- 行间距可配置:行与行之间的距离按字号倍数(1.0–2.5,默认 1.35),设置后即时应用
- Ctrl+点击 / F12 跳转:C# 中点击属性、函数、类型等符号跳到它的定义,没有定义时跳到实现;同文件内直接
  移动光标,跨文件打开对应文件并定位(与语言服务器实时查询)
- 库符号跳转:NuGet 包与框架里的符号(如 `JsonSerializer.Serialize`、`Design.IsDesignMode`)跳到其程序集的
  反编译源(csharp-ls 的 metadata-uris 特性,经 `csharp/metadata` 取回),以只读文档在标签中打开;反编译
  结果缓存在本地应用数据目录(按程序集分目录)
- 反编译源里的语言功能:文档以服务器给它的 `csharp:` URI 打开并附加语言服务器,所以服务器认得它,悬停、
  补全、语义高亮、折叠、大纲、CodeLens 在反编译源里照常工作;从反编译源继续 Ctrl+点击,能跳到别的反编译
  类型,也能跳回项目里的文件。跳到同一个反编译源内部声明的符号时服务器给不出位置(那不是磁盘上的文件),
  改由文档的大纲定位声明。已知限制:核心库经类型转发的符号(如 `Environment.Is64BitProcess`)服务器
  反编译不了,无法跳转;csharp-ls 反编译时没有给 ILSpy 传引用解析,方法体是 `throw null;` 桩,反编译源
  可读签名、文档注释与特性,读不到方法体
- Ctrl+悬停时编辑器的悬停卡让位(点击穿透):它画在符号行上方并压住行首,不让它挡住指针,下划线与手型
  光标便不会在移动时来回闪;Ctrl+点击穿过卡片落在代码上
- XAML ↔ 代码关联:`Foo.axaml.cs` 在文件树里嵌套在 `Foo.axaml` 下(见「项目与资源管理器」);XAML 中 Ctrl+点击
  事件属性值(如 `Click="OnApply"`)或 `x:Class` 跳到 `.cs` 中的处理函数或类声明
- 行内错误提示(Error Lens 风格):语言服务器的每个问题以红 / 橙 / 蓝文字直接显示在出错行末尾,悬停
  波浪线仍可看细节;可在设置中开关。**已知限制**:代码折叠期间行内提示自动隐藏(折叠会改变行的可见
  位置,错位的消息比没有消息更糟)
- 自动保存:输入停止约 1 秒后自动写盘,可在设置中开关
- 编辑器字体:字族、字号、字重可调,改动即时应用到已打开与新开的编辑器(字重是编辑器 typeface 的真实
  字重,正文、行号、补全列表与内联建议都跟随;这依赖对 TKCode.Arc 的定制,见「构建与运行」)
- 写回文件时保留 UTF-8 字节序标记(BOM)
- 导航历史(后退 / 前进):顶栏的左右箭头像 Rider 一样在访问过的位置之间来回,每个位置是「文档 + 光标所在
  行」。切换标签、打开文件、Ctrl+点击 / F12 跳转,以及光标一次移动超过 5 行,都会记入历史;后退回到跳转
  之前的位置,前进再去回来。鼠标左侧的两个侧键(后退 / 前进)做同样的事。文档关闭后它的位置随之移出历史,
  后退不会把已关闭的文件重新打开;两个箭头只在编辑器页面可用

### 界面

- 主题:浅色 / 深色 / 跟随系统,八种强调色,顶栏一键切换
- 布局:资源管理器与输出面板可折叠,分栏比例可拖动;窗口大小、位置与最大化状态记忆
- 光标形状取自系统光标主题(Hyprland hyprcursor);悬停与移动时光标稳定,不在样式间闪动
- 多语言:English / 简体中文 / 繁體中文,即时切换
- 输出面板:语言服务器的运行日志;状态栏:项目名、服务器状态、根目录
- Linux 下使用会话合成器的系统光标主题(Hyprland)

### 设置

- 外观与强调色、界面语言
- 编辑器:自动保存、行内错误提示、字体、字号、字重、行间距
- C# 语言服务器的启动命令与参数
- 全部偏好保存在应用数据目录的 `settings.json`,每次改动即写入

## 构建与运行

需要 .NET 11 SDK(见 `global.json`)。TKCode.Arc 以 git 子模块引入,克隆时要带上它:

```bash
git clone --recurse-submodules <repo>                   # 或克隆后执行 git submodule update --init
dotnet run --project Yuri.Rider                         # 调试运行
dotnet build Yuri.Rider/Yuri.Rider.csproj               # 只构建 app 及其依赖到的 Arc 项目(net11.0)
dotnet publish -c Release Yuri.Rider/Yuri.Rider.csproj  # 发布(Release 配置开启 NativeAOT)
```

主要依赖:Avalonia 12.2.1、CommunityToolkit.Mvvm,版本集中定义在 `Directory.Packages.props`。

`Yuri.Rider.slnx` 只列出 `Yuri.Rider` 项目。若 IDE 未还原 `TKCode.Arc.Blocks.*`、`TKCode.Arc.Monarch` 等传递引用的
项目并报 `NETSDK1004: Assets file ... not found`,先在终端运行 `dotnet restore Yuri.Rider/Yuri.Rider.csproj`。

### TKCode.Arc 源码依赖(仓库根目录的 `TKCode.Arc/`,与 `Yuri.Rider/` 平级)

TKCode.Arc 不走 NuGet:与 `Yuri.Rider/` 平级的 `TKCode.Arc/` 是它的 fork 子模块,版本以主仓库记录的提交为准,
`Yuri.Rider/Yuri.Rider.csproj` 直接引用其中的项目。本项目的编辑器定制改在 fork 里,上游有对应的公开接口后可以撤回:

- 编辑器 typeface 跟随 `FontWeight` / `FontStyle`(`CodeEditorView.UpdateFont`,正文、行号、小地图、
  补全列表与内联建议一致);上游只画 Regular
- Arc 的项目互相以 ProjectReference 相连,所以用到的五个包(TKCode.Arc、Blocks、Editor.Controls、Fonts、
  Icons.Lucide)必须一起从源码引用,与 NuGet 包混用会得到两份同名程序集
- NuGet 包随 buildTransitive 目标分发的两个源码生成器(Foundation 的主题 / 本地化目录生成器、Lucide 的
  图标裁剪生成器)在 `Yuri.Rider.csproj` 里手动接成 analyzer,并导入各自的 buildTransitive 目标

同步上游时在子模块里取新的提交(或把定制的提交变基过去),再在主仓库提交新的子模块指针。

## 项目结构

| 目录 | 内容 |
| --- | --- |
| `Yuri.Rider/Pages` | 首页、项目页、设置页 |
| `Yuri.Rider/Views` | 主窗口、工作区(资源管理器 + 编辑器 + 输出面板) |
| `Yuri.Rider/ViewModels` | 各页面与工作区的视图模型 |
| `Yuri.Rider/Controls` | 移植自 Arc 的 TreeView(展开动效更快)、行内错误层与编辑器几何计算 |
| `Yuri.Rider/Lsp` | C# 语言服务器的查找、启动、连接与消息线路上的诊断 / 跳转 |
| `Yuri.Rider/Settings` | 设置模型与持久化 |
| `Yuri.Rider/Localization` | 界面文本(en-US / zh-CN / zh-TW) |
| `Yuri.Rider/Models` | 项目、文件树节点、编辑器字体等模型 |
| `TKCode.Arc` | TKCode.Arc 的 fork 子模块,与 `Yuri.Rider/` 平级(源码依赖,编辑器定制在这里) |

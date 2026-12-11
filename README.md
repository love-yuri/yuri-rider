# Yuri.Rider

使用 Avalonia 构建的桌面 C# 代码编辑器：自己绘制的标题栏里有主菜单、后退 / 前进和项目的名字，左边是文件树，右边是
带标签页的代码编辑器，由 Roslyn 语言服务器提供诊断、语义高亮、代码补全、跳转定义和行内提示。界面的标题栏、
按钮、开关、工具提示和设置窗口是按 TKCode.Arc 的样式移植成本仓库自己的控件（`Yuri.Rider/Controls` 下的 `TitleBar`、
`Buttons`、`Toggles`、`Selects`、`SpecialInputs`、`DocumentTabs`、`FluidTabs`，不引用 TKCode.Arc）；主菜单的模板也从
它移植，但外观和滚动条一样参照 Apple 的 Human Interface Guidelines，是本仓库自己的（`Menus`、`ScrollBars`）；其余以
Avalonia 与 Fluent 主题为基础。编辑器控件（`CodeEditor`）的源码在本仓库的 `Editor/` 下。

## 已完成功能

### 窗口与主菜单

- 窗口有自己绘制的标题栏（高 40）：左边是主菜单按钮、**后退 / 前进**和项目的名字，右边是最小化 / 最大化 / 关闭，图标都
  落在标题栏的正中。拖动标题栏移动窗口，双击最大化或还原；窗口在屏幕上的位置、大小和最大化状态都记着
- 主菜单按钮点开的菜单（`Yuri.Rider/Controls/Menus`）参照 Apple 的 HIG：一块圆角 10 的浮层带着阴影从按钮下展开，行高
  28、圆角 6、13 px 的字；鼠标或键盘所在的那一行用文字的颜色填满、字换成背景色，高亮直接跳过去不滑动；菜单开着时
  按钮保持按下的样子。内容是：**文件 → 打开项目…**，一条细线，然后**设置**。没有打开项目时它也在，设置不用先打开项目
  - 鼠标停在**文件**上或按 → 展开子菜单，Esc 先收起子菜单、再关掉整个菜单并把焦点交还给按钮；↑ ↓ 在行间移动（跳过
    细线），Enter 选择；点菜单外面（包括标题栏）关闭
- 没有打开项目时是主页，中间一个「打开项目…」按钮（Arc 的主按钮）：选择解决方案（`.sln` / `.slnx`）或 C# 项目
  （`.csproj`）
- 一次只打开一个项目。从主菜单再打开一个时，当前项目有未保存更改的文档先逐个询问（保存 / 丢弃 / 取消），然后它的
  语言服务器停下，新项目取代它
- 文件树显示所打开的文件所在目录下的内容；语言服务器加载的是解决方案，打开的是项目文件时则只加载这一个项目
- 关闭窗口时，有未保存更改的文档逐个询问：保存 / 丢弃 / 取消
- 询问和提示（`Yuri.Rider/Views/MessageDialog`）是应用自己的小窗口：标题栏里是问题和关闭按钮，下面是正文和 Arc 的
  按钮——次要的在前，主操作（回车选中的那个）在后；Esc 和关闭按钮等于「取消」

### 后退 / 前进

像浏览器一样记着光标到过的地方（`Yuri.Rider/ViewModels/NavigationHistory.cs`）：

- 记住的是在编辑器里停了 0.3 秒以上的位置（只算当前显示的文档，没显示的文档里光标被程序挪动不算）、跳转定义之前和之后
  的位置、切换过去的文档；同一行里的移动算一条，最多 200 条；后退之后去了新的地方，前面的「前进」记录就没有了
- 标题栏的 ← →，以及鼠标左侧的两个侧键（后退 / 前进），在它们之间来回；没有可去的地方时按钮是灰的
- 回到的文档已经关了就重新打开。跳回去的位置显示在编辑器的屏幕中间，不在顶上

### 资源管理器

- 左侧的文件树：点文件夹展开或收起，点文件在编辑器中打开。暂时只有文件视图，没有解决方案视图
- 跳过隐藏目录（以 `.` 开头）、`bin` 和 `obj`，不跟随符号链接
- 按文件类型显示图标；XAML 文件的代码隐藏文件（`Foo.axaml.cs`）嵌套在 `Foo.axaml` 节点下，点 XAML 节点会打开它并展开
  其下的代码文件
- 面板标题按 Rider 新 UI 的样式：40 高，背景 `#2B2D30`，标题 13 pt 半粗，下面一条 `#1E1F22` 的分隔线；右侧的
  「全部展开 / 全部收起」用的是 Rider 的图标（16 px），平时是次要文字的灰色，鼠标悬停时变亮、底色 `#FFFFFF16`，
  按下时 `#FFFFFF26`。
  「全部收起」和 Rider 一样留下根节点不收起，项目下的第一层仍然看得见；文件夹的展开与收起有动效
- 文件树与编辑器之间的分隔条可以拖动

### 编辑器

- 编辑器上方是标签栏（`Yuri.Rider/Controls/DocumentTabs`，TKCode.Arc 的卡片式标签，高 40）：每个打开的文档一张标签，
  当前文档是一张上圆角的卡片，底边连进编辑器，切换时卡片滑过去。有未保存更改的标签带 `*`；从程序集反编译出来的文件
  （元数据）带一把锁，只读
- 关闭标签：鼠标悬停的标签和当前标签右边有 ×，点它关闭；中键单击标签、或标签有键盘焦点时按 Delete 也关闭。有未保存
  更改先询问（保存 / 丢弃 / 取消）；关掉的是当前文档时，右边那一个（末尾则是左边那一个）接着打开
- 标签放不下时横向滚动，两端有淡出和滚动按钮，当前标签总会滚进视野。← → 在标签间移动，这时键盘焦点留在标签栏，
  Enter 回到编辑器；点标签之后可以直接输入
- 语法高亮（Monarch 分词器，90 种内置语言）；已知类型的文本文件都能打开，其他类型只打开 5 MB 以内、不含 NUL 字节的
  文件，二进制文件不打开
- 编辑：撤销 / 重做、多光标、括号匹配与括号着色、缩进参考线、自动缩进、小地图与滚动条上的概览标尺
- 行操作：复制行、移动行、复制选区、删除行、连接行、行排序、去重、去行尾空白、转换大小写与命名风格、切换注释、
  调整缩进（见 `Editor/Controls/Contrib/Editing/EditingActions.cs`）
- 整词移动与删除、智能选区（扩大 / 缩小选区）、当前单词的高亮、剪贴板、拖放
- 代码折叠：行号旁的折叠箭头，以及折叠 / 展开的命令
- **代码补全**（见下面的「代码补全」）：输入时自动出现，↑ ↓ 选择，Enter / Tab 或点击填入；方法带上 `()`、光标在括号里，
  事件带上 `+= (…) => { }`
- **跳转定义**：F12，或按住 Ctrl 单击（跳转后的文件同样有高亮、补全和跳转），跳到的那一行显示在屏幕中间
- 保存：Ctrl+S；写回文件时保留 UTF-8 字节序标记（BOM）。可以打开自动保存：停止输入一秒后自己写回文件

### 代码补全

由语言服务器提供（现在只有 C#），编辑器一侧是 `Editor/Controls/Contrib/Suggest/`：

- 输入一个字母后列表就出现，并选中第一项；之后每敲一个字母在本地立即过滤，不必等服务器
- `.` 等触发字符直接列出成员。输入了字母（选中了一项）时，再输入 `.` `,` `;` `(` 等字符接受这一项并输入这个字符；
  关键字（`public`、`const` …）后输入空格也接受。列表还没到就输入了提交字符时，先等这个词的列表（最多 200 ms）再决定
  接受什么
- **`{` 不弹补全**：Roslyn 把 `{` 也当作触发字符，会把一大串类型列出来。这里只有它开的是插值字符串的洞（`$"…{`）时才
  弹列表；其余时候 `{` 只让已开着的列表关掉，之后按 Enter 是换行，不会填进一个类型
- 列表里什么都没输入时（只敲了 `.`，或按了 Ctrl+Space）不预选任何一项：Enter 是换行，直接输入 `.` `,` `;` 也不会
  填入；要用键盘选就按 ↑ ↓
- ↑ ↓ 在列表里移动，翻页键一次移一页，鼠标滚轮也可以；Enter / Tab 填入选中的项，Esc 关闭；点击一项即填入
- **填入什么**（C#，`Editor/Lsp/CSharpCompletion.cs`）：
  - 方法、构造函数、局部函数和 `new` 后面的类型：填入时带上 `()`，光标在括号里（`calculator.Add(|)`、`new Calculator(|)`）
  - 行首经 `obj.` 列出的事件：填入 `order.Changed += (sender, e) => { };`，光标在 `{` 和 `}` 之间。参数名取自事件的委托
    类型：`EventHandler` / `EventHandler<T>` 是 `sender, e`；`Action<…>`、`Func<…>` 按类型参数的个数是 `arg1`、`arg2` …；
    解决方案源码里声明的委托用它自己声明的参数名（`workspace/symbol` 找到声明后读那个文件）
  - 输入标点来接受时，`.` `;` `?` 留下括号（`calculator.Add().`、`calculator.Add();`），其余标点只填名字、光标在名字后面：
    `calc.Sub` + `(` 得到 `calculator.Subtract()`，`Console.WriteLine(calc.Ad` + `)` 得到 `Console.WriteLine(calculator.Add)`
  - 不加括号的地方：`nameof(` 里，`+=` / `-=` 后面（`handler += calculator.Add;`，方法作为方法组传过去），以及代码片段
  - 一次填入是一步撤销；服务器为这一项补的 `using` 一起加上（接受 `new StringBuilder()` 时文件上面多出 `using System.Text;`）
  - 已知限制：程序集里不是 `EventHandler` / `Action` / `Func` 的委托类型按 `(sender, e)` 假定；事件只在行首经成员访问列出时
    才带上处理器（`if (order.Changed` 里只填名字）；`var d = obj.Method;` 这种把方法赋给委托的写法，按 Enter 仍然带括号
- Ctrl+Space 随时呼出；列表开着时再按一次展开 / 收起右下方的文档说明
- 列表里每项左边是类型的字母（方法 M、类 C、接口 I …），下面是选中项的签名和文档
- 性能：编辑器一就绪就在后台向服务器要一次补全、解析一项、访问一次成员，把服务器和字体排版的冷启动走完。实测（无窗口
  运行 + 真实的 Roslyn 语言服务器）输入第一个字母后约 130 ms 出现列表（其中服务器约 60 ms），之后每个字母 13–30 ms，
  输入 `.` 后 10–30 ms

### 跳转定义

- F12 跳到光标处符号的定义；按住 Ctrl 时符号下出现下划线、鼠标变成手形，单击即跳转（macOS 上是 Cmd）
- 定义在另一个文件里：工作区打开那个文件并选中定义处；在当前文件里：光标移过去。跳转过去的文件照常连着语言服务器，
  高亮、补全、跳转都在。目标显示在编辑器的屏幕中间，不用找跳到哪儿了
- 定义在程序集里（如 `System.Console`）：语言服务器把反编译出来的源码写到临时目录的 `MetadataAsSource` 下，工作区打开它，
  标签上带一把锁，编辑器只读；在它里面仍然可以 F12 / Ctrl 单击继续跳转
- 跳转之后按后退（标题栏的 ← 或鼠标侧键）回到跳转前光标所在的位置：按住 Ctrl 单击时记的是单击的那个符号的位置，不是
  单击之前光标所在的行；跳到的文档里原先留着的光标不算数，不会后退到它的开头

### 设置

主菜单的**设置**打开一个悬浮在主窗口正中的设置窗口，和主窗口一样是应用自己的外框（标题栏里是标题和关闭按钮）：
左边是页面列表（字体、常规；`Yuri.Rider/Controls/FluidTabs`，TKCode.Arc 的设置页样式），选中的那一页底下有一块滑过去
的高亮和左边一条竖线；右边是设置，每一页是一节，上下排在一个滚动区域里：点一页滚到它那一节，滚动时选中的页也跟着变。
下面的「取消」「确定」是 Arc 的按钮（次要的在前，主操作在后）。改了什么，打开着的编辑器立即跟着变，光标和滚动位置
不变；「确定」保存（`settings.json`），「取消」和 Esc 恢复成打开设置之前的样子。

- **字体**：已安装的等宽字体（每台电脑不同）和字重（常规 / 中等 / 半粗 / 粗体）是 Arc 的下拉选择框
  （`Yuri.Rider/Controls/Selects`）：点字段，菜单从它下面展开，滚到当前的那一项并打勾；↑ ↓ 在选项间移动，Enter 选择，
  Esc 收起；也可以在字段上按住、拖到一项上再松开
- 大小（8–40）和行间距（1–2 倍）是 Arc 的数字输入框（`Yuri.Rider/Controls/SpecialInputs`）：两头的 − 和 + 各走一步，
  按住会连续步进并加速；也可以直接输入，Enter 确认，Esc 撤回正在输入的数。↑ ↓ 步进，PageUp / PageDown（或按住
  Shift）一次十步，Home / End 到两端；超出范围的值回到范围里，字母打不进去
- 字体页下面是一段代码的预览
- **常规**：自动保存开或关（右侧是 Arc 的开关）

### Roslyn 语言服务器

应用启动微软的 Roslyn 语言服务器（`roslyn-language-server` 包里的 `Microsoft.CodeAnalysis.LanguageServer`），
通过 stdio 与它通信，并告诉它加载打开的解决方案或项目：

- **查找**：在程序所在目录的 `RoslynLs/` 里找（最多往下搜 8 层目录），依次取 `Microsoft.CodeAnalysis.LanguageServer.exe`、
  `roslyn-language-server.exe`，再是可用 `dotnet` 运行的同名 `.dll`。路径暂时不能配置
- **打开文档的时机**：加载着解决方案或项目时，等服务器报告加载完成（`workspace/projectInitializationComplete`）再把文档
  打开。在那之前打开的文件会被当成没有引用的独立程序，补全和诊断都不对
- **诊断**：错误和警告以波浪线显示，并在行末以彩色文字直接写出消息（Error Lens 风格）。Roslyn 语言服务器不再主动推送
  诊断：文档打开和每次修改后客户端向它拉取（`textDocument/diagnostic`），解决方案加载完成时再拉一次
- **语义高亮**：类型、方法、字段、参数、命名空间等按 VS Code Light+ / Dark+ 的调色板着色
- **代码补全**（`textDocument/completion`、`completionItem/resolve`；事件的处理器另用 `workspace/symbol` 找委托的声明）和
  **跳转定义**（`textDocument/definition`）。服务器发回的
  文件地址里盘符的冒号是编码过的（`file:///c%3A/Users/…`），客户端把它还原成能用的路径
- **行内提示**（参数名、推断类型等）、**文档高亮**（同一符号的其它出现处）、**代码折叠区域**、**格式化**（整篇文档、
  选区，以及输入 `}` `;` 等字符时）、**智能选区**、**链接编辑**（同时修改成对出现的标识符）
- 没有语言服务器时（找不到 `RoslynLs/`，或它启动后退出），编辑器上方显示原因，编辑和保存照常可用
- 加载解决方案或项目期间，状态栏右侧有一条 200 px 宽的进度条（`Yuri.Rider/Controls/LoadingBar.cs`）：不知道进度是多少，
  所以是一段来回滑动的填充；服务器报告加载完成它就消失
- 语言服务器只服务 C# 文件

### 界面

- 以 Avalonia 与 Fluent 主题为基础，浅色 / 深色跟随系统；强调色是编辑器调色板的中性色
- 滚动条是本仓库自己的主题（`Yuri.Rider/Controls/ScrollBars`），取代 Fluent 的，文件树、编辑器、菜单和设置里都是它。
  外观参照 macOS 的滚动条（Apple 的 HIG）：没有轨道和箭头，只有一根圆头的滑块，有可滚动的内容时一直在；条宽 12，
  滑块静止时 3 宽，指针进入这条或拖动它时变宽到 5，离开半秒后变回去；整条都能点，滑块旁点一下滚动一页。
  滑块是黑色或白色的半透明（浅色下黑 45%，深色下白 40%，和底色至少 3:1 的对比度）
- 标题栏、按钮、开关、下拉选择框、数字输入框、工具提示、标签栏和设置窗口是本仓库自己的控件，按 TKCode.Arc
  的样式移植，不引用它：标题栏 40 高，右边是 30 × 30 的最小化 / 最大化 / 关闭；按钮是 44 高的胶囊，按下时轻轻缩小；
  工具提示是圆角的气泡。颜色用的是本应用的「Chrome」（框架）和「Editor」（调色板）两组画刷，各在 `App.axaml` 和
  `Editor/Controls/Themes/EditorTheme.axaml`
- 主菜单按钮、标题栏的按钮和文件树的标题用的是 Rider 新 UI 的灰色（深色下 `#2B2D30`，浅色下 `#F7F8FA`）
- 界面文本随系统语言：English / 简体中文 / 繁體中文
- 记住窗口的位置、大小和最大化状态，以及编辑器的设置（字体、字重、行间距、自动保存），都在应用数据目录下的
  `settings.json`
- 光标形状取自系统光标主题（Hyprland hyprcursor）

## 暂未实现

编辑器控件目前保留代码的渲染、基本编辑、代码补全和跳转定义。下面这些已从源码中去掉，以后需要时再加回：

- 查找 / 替换、悬浮提示、参数提示、跳转引用 / 实现 / 类型定义、重命名、代码操作、CodeLens、文档符号大纲、粘性滚动、
  链接点击、取色器、内联补全、代码片段
- 解决方案视图的树、打开文件夹、最近项目、输出面板
- 设置界面里的其它页面（外观、语言、语言服务器路径等）

## 构建与运行

需要 .NET 11 SDK（见 `global.json`）。Roslyn 语言服务器需要 .NET 10 或更高的运行时。

```bash
dotnet build Yuri.Rider.slnx                            # 引擎、语言客户端、编辑器控件和应用
dotnet run --project Yuri.Rider                         # 调试运行
dotnet publish -c Release Yuri.Rider/Yuri.Rider.csproj  # 发布（Release 配置开启 NativeAOT）
```

主要依赖：Avalonia 12.2.1、CommunityToolkit.Mvvm，版本集中定义在 `Directory.Packages.props`。

### 放置 Roslyn 语言服务器

应用从自己的程序所在目录的 `RoslynLs/` 启动语言服务器。从
[`roslyn-language-server`](https://www.nuget.org/packages/roslyn-language-server) NuGet 包里取出对应平台的
`tools/<tfm>/<rid>/` 下的全部文件，放进输出目录：

```
Yuri.Rider/bin/Debug/net11.0/
  Yuri.Rider.dll
  RoslynLs/
    Microsoft.CodeAnalysis.LanguageServer.exe
    ...
```

发布时同样把它放进发布目录的 `RoslynLs/`。`RoslynLs/` 不进 git。

## 项目结构

| 目录 | 内容 |
| --- | --- |
| `Yuri.Rider/Views` | 主窗口（自己绘制的标题栏）、主页、工作区（文件树 + 标签栏 + 编辑器 + 状态栏）、设置窗口、消息对话框 |
| `Yuri.Rider/ViewModels` | 主视图模型、工作区、文档、导航历史（`NavigationHistory`）、设置窗口 |
| `Yuri.Rider/Models` | 打开的项目、文件树节点、可编辑的文件类型、XAML 与代码隐藏的关联 |
| `Yuri.Rider/Lsp` | `RoslynLanguageServer`：查找、启动、告知加载内容、退出处理 |
| `Yuri.Rider/Controls` | 文件树（`TreeView` 等）、动效库（`Motion`）、窗口的标题栏（`TitleBar/`）、主菜单（`Menus/`）、滚动条（`ScrollBars/`）、按钮（`Buttons/`）、开关（`Toggles/`）、下拉选择框（`Selects/`）、数字输入框（`SpecialInputs/`）、弹出层（`Popups/`）、编辑器的标签栏（`DocumentTabs/`）、设置页（`FluidTabs/`）、进度条、图标路径 |
| `Yuri.Rider/Platform` | 系统光标主题（hyprcursor） |
| `Yuri.Rider/Localization` | 界面文本（English / 简体中文 / 繁體中文） |
| `Yuri.Rider/Settings` | 窗口位置和编辑器设置的持久化；把字体设置写给编辑器（`EditorAppearance`） |
| `Editor/Controls` | `CodeEditor` 控件（命名空间 `Yuri.Rider.Editor`），主程序直接引用它；补全列表在 `Contrib/Suggest`，跳转定义在 `Contrib/GoToDefinition` |
| `Editor/Engine` | 编辑器引擎（命名空间 `Yuri.Rider.Editor.Engine`）：文本模型、视图模型、光标、Monarch 分词器 |
| `Editor/Lsp` | Language Server Protocol 客户端（命名空间 `Yuri.Rider.Editor.Lsp`）；接受补全时填入什么由 `CSharpCompletion.cs` 决定 |

编辑器的三个工程在解决方案的 `Editor` 文件夹里，以后编辑器控件从 `Editor/` 目录发布：改编辑器就在 `Editor/` 里改。
主程序只引用 `Editor/Controls`，只用到两样东西——`CodeEditor` 控件和它连带的 `LanguageClient`（`Editor/Lsp`）；
引擎的内部类型不露出到编辑器之外。

## 第三方代码与许可

编辑器、文件树、动效库和图标来自 TKCode.Arc（MIT），标题栏、按钮、开关、下拉选择框、数字输入框、标签栏、
设置页和进度条的样式也从它移植，主菜单从它移植了模板（外观参照 Apple 的 HIG）；引擎移植自 VS Code / Monaco 编辑器
（MIT），主菜单和文件树标题上的三个图标来自 JetBrains Rider（Apache 2.0）。各许可见
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

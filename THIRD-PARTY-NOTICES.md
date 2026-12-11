# 第三方许可声明

Yuri.Rider 的编辑器、文件树控件、动效库和图标，以及窗口的标题栏、主菜单、按钮、开关、下拉选择框、数字输入框、编辑器
的标签栏、设置窗口和进度条，来自下列项目。各许可的原文保持不变。

## TKCode.Arc

- 来源：<https://github.com/AIDotNet/TKCode.Arc>。编辑器、文件树、动效库和图标取自版本 1.3.2，提交
  `24c7bdd8bc98677c00859e5942a71ee2e99dad72`；标题栏、标签栏、设置窗口和进度条取自版本 1.3.4-preview.4，提交
  `1bb64a0d4fc942a08ae1d805302137ca8edb11f0`。
- 本仓库中的位置（箭头后是上游的路径）：
  - `Editor/Engine` ← `src/TKCode.Arc.Editor`（编辑器引擎：文本模型、视图模型、光标、Monarch 分词器）；
  - `Editor/Lsp` ← `src/TKCode.Arc.Editor.Lsp`（Language Server Protocol 客户端）；
  - `Editor/Controls` ← `src/TKCode.Arc.Editor.Controls`（Avalonia 的 `CodeEditor` 控件）；
  - `Yuri.Rider/Controls/TreeView.cs`、`TreeViewItem.cs`、`TreeViewRow.cs` ← `src/TKCode.Arc/Tables/TreeView`，
    `TablesTreeRowsPanel.cs` ← `src/TKCode.Arc/Tables/_SharedA`；
  - `Yuri.Rider/Controls/Motion/`、`GlidingIndicator.cs`、`ListKeyboardNavigator.cs`、`Icons.cs` ← `src/TKCode.Arc.Core`；
  - `Yuri.Rider/Controls/TitleBar/`（`ChromeWindow`、`TitleBar`、`TitleBarPanel`、`WindowCaptionButtons`、
    `WindowCaptionButton` 及两个主题文件）← `src/TKCode.Arc/Content/ArcWindow`；
  - `Yuri.Rider/Controls/DocumentTabs/`（`DocumentTabs`、`DocumentTab`）← `src/TKCode.Arc/Navigation/Tabs`，只取卡片式
    （Card 变体）的标签列表；
  - `Yuri.Rider/Controls/FluidTabs/`（`FluidTabControl`、`FluidTabItem`）← `src/TKCode.Arc/Navigation/FluidTabControl`；
  - `Yuri.Rider/Controls/TabListPanel.cs` ← `src/TKCode.Arc/Navigation/Tabs/TabsListPanel.cs`（FluidTabControl 的列表面板
    与它是同一份）；
  - `Yuri.Rider/Controls/Popups/FloatingPopup.cs` ← `src/TKCode.Arc.Core/Primitives/Popups`（ArcPopup、ArcPopupFrame 和
    ArcPopupMotions）；
  - `Yuri.Rider/Controls/Motion/Transitions.cs` ← `src/TKCode.Arc.Core/Motion/SpringTransitions.cs`，
    `ControlSize.cs` ← `src/TKCode.Arc.Core/Primitives`（ControlSize 和 FieldVariant），
    `Menus/SubmenuSafeZone.cs` ← `src/TKCode.Arc.Core/Services/SubmenuSafeZone.cs`；
  - `Yuri.Rider/Controls/Menus/`（`DropdownMenu`、`MenuSurface`、`MenuEntry`、`MenuEntrySeparator` 及两个主题文件）←
    `src/TKCode.Arc/Menus`（`DropdownMenu` 与 `_Shared`）；
  - `Yuri.Rider/Controls/Buttons/`（`ArcButton` 及主题）← `src/TKCode.Arc/Buttons/Button`；
  - `Yuri.Rider/Controls/Toggles/`（`Switch` 及主题）← `src/TKCode.Arc/Toggles/Switch`；
  - `Yuri.Rider/Controls/Selects/`（`Select` 及它的选项列表、菜单、数值滚动和主题）← `src/TKCode.Arc/Selects/Select` 与
    `src/TKCode.Arc/Selects/_Shared`；
  - `Yuri.Rider/Controls/SpecialInputs/`（`NumberField`、`FieldTextBox`、`FieldFrame`、`FieldIconButton`、播报用的实时区域
    及主题）和 `Yuri.Rider/Controls/RollingDigits.cs` ← `src/TKCode.Arc/SpecialInputs/NumberField`、
    `src/TKCode.Arc/SpecialInputs/_Shared`、`src/TKCode.Arc/TextFields/_Shared` 和
    `src/TKCode.Arc.Core/Primitives/RollingDigits.cs`；
  - `Yuri.Rider/Controls/Overlays/TooltipText.cs` ← `src/TKCode.Arc/Overlays/Tooltip`（气泡本身是 Avalonia 的 ToolTip，
    样式在 `App.axaml`）；
  - `Yuri.Rider/Controls/Glyph.cs` ← `src/TKCode.Arc.Core/Primitives/ArcGlyph.cs`，
    `ShrinkRow.cs` ← `src/TKCode.Arc.Core/Primitives/Layout/ArcShrinkRow.cs`；
  - `Yuri.Rider/Controls/LoadingBar.cs` 是本仓库自己写的，轨道的样式参照 `src/TKCode.Arc/Progress/Progress/ProgressTrack.cs`。
- 修改：命名空间改为本仓库的；编辑器去掉了本应用没有的功能（补全、悬浮、查找、代码操作、重命名等）以及
  只为它们服务的代码；界面的各控件只留下本应用用得上的部分（例如标签栏只有卡片式，设置页的标签列表只在左边，
  下拉选择框没有标签系统和取值选择器，数字输入框没有可空值和拖动标签），颜色换成编辑器调色板的，焦点环放在
  模板里；主菜单的主题只保留上游的模板结构，外观（圆角、行高、高亮）改成了本仓库参照 Apple Human Interface
  Guidelines 的样式；其余改动写在各文件开头的注释里。

```
MIT License

Copyright (c) 2026 TKCode.Arc contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Arc（uiarc.dev）的免费组件

TKCode.Arc 用 Avalonia 重新实现了 Arc 的免费组件；本仓库的文件树、动效预设和悬浮指示器沿用其设计与动效数值。

```
MIT License

Copyright (c) 2026 Elia Kuratli

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Lucide 图标

`Yuri.Rider/Controls/Icons.cs` 的图标路径来自 Lucide（lucide-static）。

```
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2026 as part of Feather (MIT).
All other copyright (c) for Lucide are held by Lucide Contributors 2026.

Permission to use, copy, modify, and/or distribute this software for any purpose with or
without fee is hereby granted, provided that the above copyright notice and this permission
notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS
SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL
THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY
DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF
CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE
OR PERFORMANCE OF THIS SOFTWARE.
```

## JetBrains Rider 图标

`Yuri.Rider/Controls/Icons.cs` 里主菜单按钮（`Menu`）和文件树标题上的「全部展开 / 全部收起」（`UnfoldVertical`、
`FoldVertical`）的路径取自 JetBrains Rider 2026.3 的图标（`menu.svg`、`expandAll.svg`、`collapseAll.svg`）。

```
Copyright 2000-2025 JetBrains s.r.o. and contributors. Use of this source code is governed by the Apache 2.0 license.
Copyright © 2000–2024 JetBrains s.r.o.

Licensed under the Apache License, Version 2.0 (the "License"); you may not use this file except in compliance
with the License. You may obtain a copy of the License at http://www.apache.org/licenses/LICENSE-2.0.

Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on
an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for
the specific language governing permissions and limitations under the License.
```

## Visual Studio Code 与 Monaco 编辑器

`Editor/Engine` 是按 Monaco 编辑器（Visual Studio Code 的 `src/vs/editor`，<https://github.com/microsoft/vscode>）
的分层、对象模型和行为写的，其中一部分是从 TypeScript 源码移植的：位置、范围和选区类型，piece tree 文本缓冲区，
文本模型及其编辑栈、事件和选项，装饰的区间树，缩进推断，撤销重做服务，光标和视图模型，上下文键和 `when` 表达式，
按键编码、键绑定和键绑定解析，命令注册表，核心编辑命令，分词，Monarch 分词器，令牌主题和内置主题，语言注册表，
括号对及其着色，缩进和括号引导线，语言特性提供程序的类型和注册表，标记服务，各编辑功能（折叠、行操作、注释、
括号匹配、缩进、多光标、单词高亮、剪贴板、拖放、链接、Unicode 高亮、格式化、链接编辑等），小地图和概览标尺，
差异算法和模糊匹配。每个移植的文件都在开头写明上游文件和提交。内置语言的定义由 monaco-editor
（<https://github.com/microsoft/monaco-editor>）的语言定义生成。

```
MIT License

Copyright (c) 2015 - present Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

monaco-editor 使用同样的 MIT 许可文本，版权为 Copyright (c) 2016 - present Microsoft Corporation。
“Monaco”和“Visual Studio Code”是微软产品的名称；本项目与微软没有关联，也未获其认可。

## 字体

- **Geist Mono**：SIL Open Font License 1.1，Copyright (c) 2023 Vercel, in collaboration with basement.studio。
  随编辑器放在 `Editor/Controls/Assets/Fonts/GeistMono/`，许可全文在同目录的 `OFL.txt`。
- **Inter**：SIL Open Font License 1.1，通过 NuGet 包 `Avalonia.Fonts.Inter` 使用。

## Roslyn 语言服务器

应用启动的是程序旁边的 `RoslynLs/` 里的 Roslyn 语言服务器（`roslyn-language-server` NuGet 包里的
`Microsoft.CodeAnalysis.LanguageServer.exe`，MIT 许可，微软出品）。它不随本仓库的源码分发；放进 `RoslynLs/` 时，
包里的 `ThirdPartyNotices.rtf` 应当一起放进去。

## 依赖

- Avalonia（MIT）。
- CommunityToolkit.Mvvm（MIT）。

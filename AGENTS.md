# 使用Avalonia构建的Yuri.Rider

## 编写说明
1. 主界面（Yuri.Rider/）使用 `TKCode.Arc` 里的代码，但是不要直接引用 而是拷贝过来 抽象为组件。使用 TKCode.Arc 编写界面代码之前，gallery/TKCode.Arc.Gallery/Docs 与 .../Demos 再获取你所用每个组件的 Markdown 页面，并且只使用其 API 参考中列出的属性与事件。
2. 代码编辑器控件是 `Editor/Controls` 里的 `Yuri.Rider.Editor.CodeEditor`（命名空间 `Yuri.Rider.Editor`，
   引擎在 `Yuri.Rider.Editor.Engine`，LSP 客户端在 `Yuri.Rider.Editor.Lsp`）；改它就在 `Editor/` 目录里改。
3. Roslyn 语言服务器是程序启动的外部进程，放在 exe 旁的 `RoslynLs` 文件夹
   （Yuri.Rider/Lsp/RoslynLanguageServer.cs），不在进程内引用 Roslyn。

## 代码样式

1. 代码样式需要符合 .editorconfig 且需要对代码进行format
2. 所有函数属性都需要添加注释、部分比较重要的字段也需要
3. 严格使用最新版.net11语法和mvvm库
4. 不要使用影响aot编译的反射语法
5. 完成任务功能需要同步 README.md

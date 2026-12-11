using System.Globalization;

namespace Yuri.Rider.Localization;

/// <summary>A text of the app's interface.</summary>
public enum AppTextKind {
    /// <summary>The home page's button, and the file picker's title.</summary>
    OpenProject,

    /// <summary>The name of the file picker's filter: solutions and project files.</summary>
    OpenProjectFileTypes,

    /// <summary>What the home page says while a project opens; {0} is the project's name.</summary>
    Loading,

    /// <summary>A project could not be opened; {0} is its name, {1} the reason.</summary>
    OpenFailed,

    /// <summary>A file cannot be shown in the editor (a binary one, or too large); {0} is its name.</summary>
    FileNotEditable,

    /// <summary>A document could not be saved; {0} is its name, {1} the reason.</summary>
    SaveFailed,

    /// <summary>The title of the unsaved-changes question.</summary>
    UnsavedChangesTitle,

    /// <summary>The unsaved-changes question; {0} is the document's name.</summary>
    UnsavedChangesMessage,

    /// <summary>Saves the changes of a document that is closing.</summary>
    Save,

    /// <summary>Closes a document and loses its changes.</summary>
    Discard,

    /// <summary>Keeps a document open, or dismisses a dialog.</summary>
    Cancel,

    /// <summary>Closes a dialog, or a document's tab.</summary>
    Close,

    /// <summary>Why there is no language server: none lies next to the program.</summary>
    LanguageServerMissing,

    /// <summary>Why there is no language server: it could not start, or it exited.</summary>
    LanguageServerExited,

    /// <summary>What the status bar says while the language server starts.</summary>
    LanguageServerStarting,

    /// <summary>What the status bar says about the running language server; {0} is its version.</summary>
    LanguageServerRunning,

    /// <summary>The file tree's heading.</summary>
    Explorer,

    /// <summary>Opens every folder of the file tree.</summary>
    ExpandAll,

    /// <summary>Closes every folder of the file tree.</summary>
    CollapseAll,

    /// <summary>What the editor area says while no document is open.</summary>
    NoDocuments,

    /// <summary>Where the caret is; {0} is the line, {1} the column.</summary>
    CaretPosition,

    /// <summary>What a tab says of decompiled code: it is shown, but not changed.</summary>
    Decompiled,

    /// <summary>The main menu's group of the project's files.</summary>
    MenuFile,

    /// <summary>The main menu's settings, and the title of the settings window.</summary>
    Settings,

    /// <summary>Keeps what was changed in the settings window, and closes it.</summary>
    Ok,

    /// <summary>The settings' page of the editors' font.</summary>
    SettingsFont,

    /// <summary>The settings' page of the editors' other settings.</summary>
    SettingsGeneral,

    /// <summary>The kind of the settings' pages: the editors'.</summary>
    SettingsEditor,

    /// <summary>The name of the editors' font.</summary>
    FontFamily,

    /// <summary>The size of the editors' font.</summary>
    FontSize,

    /// <summary>The weight of the editors' font.</summary>
    FontWeight,

    /// <summary>The height of the editors' lines.</summary>
    LineSpacing,

    /// <summary>Whether the editors save their documents by themselves.</summary>
    AutoSave,

    /// <summary>When the editors save their documents by themselves.</summary>
    AutoSaveHint,

    /// <summary>What the fonts the settings list are.</summary>
    MonospacedFonts,

    /// <summary>The text the settings show in the font that is set.</summary>
    Preview,

    /// <summary>The weight of a font that is neither bold nor thin: the fonts' own.</summary>
    WeightNormal,

    /// <summary>A weight of a font a little heavier than its own.</summary>
    WeightMedium,

    /// <summary>A weight of a font between its own and bold.</summary>
    WeightSemiBold,

    /// <summary>The heavy weight of a font.</summary>
    WeightBold,

    /// <summary>The button at the top left that opens the main menu.</summary>
    MainMenu,

    /// <summary>Goes back to where the caret was before; the button at the top, and the mouse's side button.</summary>
    NavigateBack,

    /// <summary>Goes forward again after going back; the button at the top, and the mouse's side button.</summary>
    NavigateForward,

    /// <summary>What the loading bar of the status bar says is going on while it shows.</summary>
    ProjectLoading,

    /// <summary>The window's minimize button, and what it does.</summary>
    MinimizeWindow,

    /// <summary>The window's maximize button, and what it does.</summary>
    MaximizeWindow,

    /// <summary>The window's maximize button while the window is maximized: it brings the window back to its size.</summary>
    RestoreWindow,

    /// <summary>The close button of a document's tab, and what it does.</summary>
    CloseTab,

    /// <summary>Scrolls the tab strip to the tabs before the ones shown.</summary>
    ScrollTabsLeft,

    /// <summary>Scrolls the tab strip to the tabs after the ones shown.</summary>
    ScrollTabsRight,

    /// <summary>What the settings' page of the font holds.</summary>
    FontNote,

    /// <summary>What the settings' page of the other settings holds.</summary>
    GeneralNote,

    /// <summary>The button of a number field that makes its value larger.</summary>
    Increase,

    /// <summary>The button of a number field that makes its value smaller.</summary>
    Decrease
}

/// <summary>The languages the app speaks.</summary>
public enum AppLanguage {
    /// <summary>English.</summary>
    English,

    /// <summary>Simplified Chinese.</summary>
    SimplifiedChinese,

    /// <summary>Traditional Chinese.</summary>
    TraditionalChinese
}

/// <summary>
/// The app's text in its three languages. The language is the system's UI language (Chinese as the system writes
/// it, anything else in English); the app has no setting of its own.
/// </summary>
public static class AppText {
    /// <summary>
    /// Each text in the order of <see cref="AppLanguage" />: English, Simplified Chinese, Traditional Chinese.
    /// </summary>
    private static readonly Dictionary<AppTextKind, string[]> s_text = new() {
        [AppTextKind.OpenProject] = ["Open project…", "打开项目…", "開啟專案…"],
        [AppTextKind.OpenProjectFileTypes] = ["Solution or project", "解决方案或项目", "方案或專案"],
        [AppTextKind.Loading] = ["Loading {0}…", "正在加载 {0}…", "正在載入 {0}…"],
        [AppTextKind.OpenFailed] = ["{0} could not be opened: {1}", "无法打开 {0}：{1}", "無法開啟 {0}：{1}"],
        [AppTextKind.FileNotEditable] = ["{0} cannot be opened in the editor.", "无法在编辑器中打开 {0}。", "無法在編輯器中開啟 {0}。"],
        [AppTextKind.SaveFailed] = ["{0} could not be saved: {1}", "无法保存 {0}：{1}", "無法儲存 {0}：{1}"],
        [AppTextKind.UnsavedChangesTitle] = ["Save changes?", "保存更改？", "儲存變更？"],
        [AppTextKind.UnsavedChangesMessage] = ["{0} has unsaved changes.", "{0} 有未保存的更改。", "{0} 有未儲存的變更。"],
        [AppTextKind.Save] = ["Save", "保存", "儲存"],
        [AppTextKind.Discard] = ["Discard", "放弃", "捨棄"],
        [AppTextKind.Cancel] = ["Cancel", "取消", "取消"],
        [AppTextKind.Close] = ["Close", "关闭", "關閉"],
        [AppTextKind.LanguageServerMissing] = [
            "The Roslyn language server was not found: put it in the RoslynLs folder next to the program. C# files open without diagnostics and semantic highlighting.",
            "未找到 Roslyn 语言服务器：请把它放到程序旁的 RoslynLs 文件夹。C# 文件可以打开，但没有诊断和语义高亮。",
            "找不到 Roslyn 語言伺服器：請把它放到程式旁的 RoslynLs 資料夾。C# 檔案可以開啟，但沒有診斷和語意醒目提示。"
        ],
        [AppTextKind.LanguageServerExited] = [
            "The Roslyn language server stopped. Restart the app to start it again.",
            "Roslyn 语言服务器已停止。重新启动应用可以再次启动它。",
            "Roslyn 語言伺服器已停止。重新啟動應用程式可以再次啟動它。"
        ],
        [AppTextKind.LanguageServerStarting] = ["Starting the Roslyn language server…", "正在启动 Roslyn 语言服务器…", "正在啟動 Roslyn 語言伺服器…"],
        [AppTextKind.LanguageServerRunning] = ["Roslyn Language Server {0}", "Roslyn 语言服务器 {0}", "Roslyn 語言伺服器 {0}"],
        [AppTextKind.Explorer] = ["Explorer", "资源管理器", "檔案總管"],
        [AppTextKind.ExpandAll] = ["Expand all", "全部展开", "全部展開"],
        [AppTextKind.CollapseAll] = ["Collapse all", "全部折叠", "全部摺疊"],
        [AppTextKind.NoDocuments] = ["Open a file from the Explorer.", "从资源管理器打开一个文件。", "從檔案總管開啟一個檔案。"],
        [AppTextKind.CaretPosition] = ["Line {0}, Column {1}", "第 {0} 行，第 {1} 列", "第 {0} 行，第 {1} 欄"],
        [AppTextKind.Decompiled] = [
            "Decompiled from an assembly: it is shown read-only.",
            "从程序集反编译的代码：只读显示。",
            "從組件反編譯的程式碼：唯讀顯示。"
        ],
        [AppTextKind.MenuFile] = ["File", "文件", "檔案"],
        [AppTextKind.Settings] = ["Settings", "设置", "設定"],
        [AppTextKind.Ok] = ["OK", "确定", "確定"],
        [AppTextKind.SettingsFont] = ["Font", "字体", "字型"],
        [AppTextKind.SettingsGeneral] = ["General", "常规", "一般"],
        [AppTextKind.SettingsEditor] = ["Editor", "编辑器", "編輯器"],
        [AppTextKind.FontFamily] = ["Font:", "字体：", "字型："],
        [AppTextKind.FontSize] = ["Size:", "大小：", "大小："],
        [AppTextKind.FontWeight] = ["Weight:", "字重：", "字重："],
        [AppTextKind.LineSpacing] = ["Line spacing:", "行间距：", "行距："],
        [AppTextKind.AutoSave] = ["Save files by themselves", "自动保存", "自動儲存"],
        [AppTextKind.AutoSaveHint] = [
            "A second after you stop typing, the changes are written to the file.",
            "停止输入一秒后，更改写入文件。",
            "停止輸入一秒後，變更寫入檔案。"
        ],
        [AppTextKind.MonospacedFonts] = [
            "The monospaced fonts installed on this computer.",
            "这台电脑上安装的等宽字体。",
            "這台電腦上安裝的等寬字型。"
        ],
        [AppTextKind.Preview] = ["Preview", "预览", "預覽"],
        [AppTextKind.WeightNormal] = ["Regular", "常规", "一般"],
        [AppTextKind.WeightMedium] = ["Medium", "中等", "中等"],
        [AppTextKind.WeightSemiBold] = ["Semibold", "半粗", "半粗體"],
        [AppTextKind.WeightBold] = ["Bold", "粗体", "粗體"],
        [AppTextKind.MainMenu] = ["Main menu", "主菜单", "主選單"],
        [AppTextKind.NavigateBack] = ["Back", "后退", "後退"],
        [AppTextKind.NavigateForward] = ["Forward", "前进", "前進"],
        [AppTextKind.ProjectLoading] = ["Loading the project", "正在加载项目", "正在載入專案"],
        [AppTextKind.MinimizeWindow] = ["Minimize", "最小化", "最小化"],
        [AppTextKind.MaximizeWindow] = ["Maximize", "最大化", "最大化"],
        [AppTextKind.RestoreWindow] = ["Restore", "还原", "還原"],
        [AppTextKind.CloseTab] = ["Close tab", "关闭标签页", "關閉索引標籤"],
        [AppTextKind.ScrollTabsLeft] = ["Scroll tabs left", "向左滚动标签页", "向左捲動索引標籤"],
        [AppTextKind.ScrollTabsRight] = ["Scroll tabs right", "向右滚动标签页", "向右捲動索引標籤"],
        [AppTextKind.FontNote] = [
            "The font the editors show code in, and how tall its lines are.",
            "编辑器显示代码所用的字体，以及行的高度。",
            "編輯器顯示程式碼所用的字型，以及行的高度。"
        ],
        [AppTextKind.GeneralNote] = ["What else the editors do.", "编辑器的其他行为。", "編輯器的其他行為。"],
        [AppTextKind.Increase] = ["Increase", "增加", "增加"],
        [AppTextKind.Decrease] = ["Decrease", "减少", "減少"]
    };

    /// <summary>The language the app speaks: the system's UI language when it is a Chinese the app knows, else English.</summary>
    public static AppLanguage Language { get; } = LanguageOf(CultureInfo.CurrentUICulture.Name);

    /// <summary>A text in the app's language. Those with a placeholder take their values in <paramref name="arguments" />.</summary>
    public static string Get(AppTextKind kind, params object[] arguments) {
        string text = s_text[kind][(int)Language];
        return arguments.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, arguments);
    }

    /// <summary>The home page's button, and the file picker's title.</summary>
    public static string OpenProject => Get(AppTextKind.OpenProject);

    /// <summary>The file tree's heading.</summary>
    public static string Explorer => Get(AppTextKind.Explorer);

    /// <summary>Opens every folder of the file tree.</summary>
    public static string ExpandAll => Get(AppTextKind.ExpandAll);

    /// <summary>Closes every folder of the file tree.</summary>
    public static string CollapseAll => Get(AppTextKind.CollapseAll);

    /// <summary>Closes a document's tab.</summary>
    public static string Close => Get(AppTextKind.Close);

    /// <summary>What the editor area says while no document is open.</summary>
    public static string NoDocuments => Get(AppTextKind.NoDocuments);

    /// <summary>What a tab says of decompiled code: it is shown, but not changed.</summary>
    public static string Decompiled => Get(AppTextKind.Decompiled);

    /// <summary>The main menu's group of the project's files.</summary>
    public static string MenuFile => Get(AppTextKind.MenuFile);

    /// <summary>The main menu's settings, and the title of the settings window.</summary>
    public static string Settings => Get(AppTextKind.Settings);

    /// <summary>Keeps what was changed in the settings window, and closes it.</summary>
    public static string Ok => Get(AppTextKind.Ok);

    /// <summary>Puts back what was changed in a dialog, and closes it.</summary>
    public static string Cancel => Get(AppTextKind.Cancel);

    /// <summary>The settings' page of the editors' font.</summary>
    public static string SettingsFont => Get(AppTextKind.SettingsFont);

    /// <summary>The settings' page of the editors' other settings.</summary>
    public static string SettingsGeneral => Get(AppTextKind.SettingsGeneral);

    /// <summary>The kind of the settings' pages: the editors'.</summary>
    public static string SettingsEditor => Get(AppTextKind.SettingsEditor);

    /// <summary>The name of the editors' font.</summary>
    public static string FontFamily => Get(AppTextKind.FontFamily);

    /// <summary>The size of the editors' font.</summary>
    public static string FontSize => Get(AppTextKind.FontSize);

    /// <summary>The weight of the editors' font.</summary>
    public static string FontWeight => Get(AppTextKind.FontWeight);

    /// <summary>The height of the editors' lines.</summary>
    public static string LineSpacing => Get(AppTextKind.LineSpacing);

    /// <summary>Whether the editors save their documents by themselves.</summary>
    public static string AutoSave => Get(AppTextKind.AutoSave);

    /// <summary>When the editors save their documents by themselves.</summary>
    public static string AutoSaveHint => Get(AppTextKind.AutoSaveHint);

    /// <summary>What the fonts the settings list are.</summary>
    public static string MonospacedFonts => Get(AppTextKind.MonospacedFonts);

    /// <summary>The text the settings show in the font that is set.</summary>
    public static string Preview => Get(AppTextKind.Preview);

    /// <summary>The button at the top left that opens the main menu.</summary>
    public static string MainMenu => Get(AppTextKind.MainMenu);

    /// <summary>Goes back to where the caret was before.</summary>
    public static string NavigateBack => Get(AppTextKind.NavigateBack);

    /// <summary>Goes forward again after going back.</summary>
    public static string NavigateForward => Get(AppTextKind.NavigateForward);

    /// <summary>What the loading bar of the status bar says is going on while it shows.</summary>
    public static string ProjectLoading => Get(AppTextKind.ProjectLoading);

    /// <summary>The window's minimize button, and what it does.</summary>
    public static string MinimizeWindow => Get(AppTextKind.MinimizeWindow);

    /// <summary>The window's maximize button, and what it does.</summary>
    public static string MaximizeWindow => Get(AppTextKind.MaximizeWindow);

    /// <summary>The window's maximize button while the window is maximized.</summary>
    public static string RestoreWindow => Get(AppTextKind.RestoreWindow);

    /// <summary>The close button of a document's tab, and what it does.</summary>
    public static string CloseTab => Get(AppTextKind.CloseTab);

    /// <summary>Scrolls the tab strip to the tabs before the ones shown.</summary>
    public static string ScrollTabsLeft => Get(AppTextKind.ScrollTabsLeft);

    /// <summary>Scrolls the tab strip to the tabs after the ones shown.</summary>
    public static string ScrollTabsRight => Get(AppTextKind.ScrollTabsRight);

    /// <summary>What the settings' page of the font holds.</summary>
    public static string FontNote => Get(AppTextKind.FontNote);

    /// <summary>What the settings' page of the other settings holds.</summary>
    public static string GeneralNote => Get(AppTextKind.GeneralNote);

    /// <summary>The button of a number field that makes its value larger.</summary>
    public static string Increase => Get(AppTextKind.Increase);

    /// <summary>The button of a number field that makes its value smaller.</summary>
    public static string Decrease => Get(AppTextKind.Decrease);

    /// <summary>
    /// The language for a BCP 47 tag: Chinese is Simplified for Hans and for China and Singapore, Traditional for the
    /// rest (Hant, Taiwan, Hong Kong); anything else is English.
    /// </summary>
    private static AppLanguage LanguageOf(string name) {
        string[] parts = name.Split('-');
        if (!parts[0].Equals("zh", StringComparison.OrdinalIgnoreCase)) {
            return AppLanguage.English;
        }

        if (parts.Skip(1).Any(part => part.Equals("hans", StringComparison.OrdinalIgnoreCase))) {
            return AppLanguage.SimplifiedChinese;
        }

        if (parts.Skip(1).Any(part => part.Equals("hant", StringComparison.OrdinalIgnoreCase))) {
            return AppLanguage.TraditionalChinese;
        }

        // Without a script the region tells: China and Singapore write simplified.
        return parts.Length == 1 || parts.Skip(1).Any(part => part.Equals("cn", StringComparison.OrdinalIgnoreCase) ||
                                                               part.Equals("sg", StringComparison.OrdinalIgnoreCase))
            ? AppLanguage.SimplifiedChinese
            : AppLanguage.TraditionalChinese;
    }
}

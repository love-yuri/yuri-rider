using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.Media;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.Commands;
using Yuri.Rider.Editor.Engine.Config;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Standalone;
using Yuri.Rider.Editor.Engine.Languages.BuiltIn;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform;
using Yuri.Rider.Editor.Engine.Platform.Markers;
using Yuri.Rider.Editor.Engine.Services;
using Yuri.Rider.Editor.Engine.ViewModel;
using EditorViewModel = Yuri.Rider.Editor.Engine.ViewModel.ViewModel;

namespace Yuri.Rider.Editor;

/// <summary>
/// A code editor modelled on the Monaco editor: a piece tree text buffer with undo, multiple cursors, auto-closing
/// pairs, auto-indent, word wrap and Monaco's keybindings.
/// </summary>
[TemplatePart(PartView, typeof(CodeEditorView))]
[TemplatePart(PartVerticalScrollBar, typeof(ScrollBar))]
[TemplatePart(PartHorizontalScrollBar, typeof(ScrollBar))]
[TemplatePart(PartAriaHost, typeof(Panel))]
[TemplatePart(PartOverlay, typeof(Canvas))]
public sealed partial class CodeEditor : TemplatedControl
{
    internal const string PartView = "PART_View";
    internal const string PartVerticalScrollBar = "PART_VerticalScrollBar";
    internal const string PartHorizontalScrollBar = "PART_HorizontalScrollBar";
    internal const string PartAriaHost = "PART_AriaHost";

    /// <summary>The canvas over the view where the features put what they show (the completion list): it draws nothing, so it lets every pointer event through to the view, and what is put on it takes the mouse.</summary>
    internal const string PartOverlay = "PART_Overlay";

    /// <summary>The completion list in the overlay (upstream's SuggestWidget).</summary>
    internal const string PartSuggestWidget = "PART_SuggestWidget";

    /// <summary>The text of the document. Setting it replaces the document and clears the undo history; typing updates it (two-way by default).</summary>
    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<CodeEditor, string>(nameof(Text), string.Empty, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    /// <summary>The language of the document, by id (<c>csharp</c>, <c>typescript</c>) or name (<c>C#</c>, <c>TypeScript</c>): its syntax highlighting and its configuration (brackets, auto-closing pairs, indentation). The 89 built-in languages of the Monaco editor are known. Default <c>plaintext</c>.</summary>
    public static readonly StyledProperty<string> LanguageIdProperty =
        AvaloniaProperty.Register<CodeEditor, string>(nameof(LanguageId), LanguageIds.PlaintextLanguageId);

    /// <summary>Whether the user cannot change the text. The cursor still moves, and text can still be selected and copied.</summary>
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(IsReadOnly));

    /// <summary>The width of a tab, in spaces (at least 1; default 4); the indent size follows it.</summary>
    public static readonly StyledProperty<int> TabSizeProperty =
        AvaloniaProperty.Register<CodeEditor, int>(nameof(TabSize), 4, coerce: static (_, value) => Math.Max(1, value));

    /// <summary>Whether Tab and auto-indent insert spaces instead of tab characters (default true).</summary>
    public static readonly StyledProperty<bool> InsertSpacesProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(InsertSpaces), true);

    /// <summary>Whether long lines wrap at the width of the editor (default false). Wrapped parts have no line number.</summary>
    public static readonly StyledProperty<bool> WordWrapProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(WordWrap));

    /// <summary>Whether line numbers show left of the text (default true).</summary>
    public static readonly StyledProperty<bool> ShowLineNumbersProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(ShowLineNumbers), true);

    /// <summary>Whether a zoomed out picture of the document shows at the right edge, with a slider to scroll it, as
    /// Monaco's <c>minimap.enabled</c> option (default true).</summary>
    public static readonly StyledProperty<bool> ShowMinimapProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(ShowMinimap), true);

    /// <summary>Whether vertical lines mark the indentation levels, with the one of the block the cursor is in highlighted,
    /// as Monaco's <c>guides.indentation</c> option (default true).</summary>
    public static readonly StyledProperty<bool> ShowIndentGuidesProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(ShowIndentGuides), true);

    /// <summary>Whether scrolling animates (the wheel, Page Up / Page Down and revealing the cursor), as Monaco's
    /// <c>smoothScrolling</c> option (default false).</summary>
    public static readonly StyledProperty<bool> SmoothScrollingProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(SmoothScrolling));

    private static readonly MonospaceLineBreaksComputerFactory s_sharedLineBreaksFactory = new(
        WrappingOptions.WordWrapBreakBeforeCharacters,
        WrappingOptions.WordWrapBreakAfterCharacters);
    private const int ImmediateTextSyncLengthLimit = 16_384;
    private static int s_nextEditorId;

    private readonly int _editorId = Interlocked.Increment(ref s_nextEditorId);
    private CodeEditorView? _view;
    private Canvas? _overlay;
    private SuggestWidget? _suggestWidget;
    private bool _syncingText;
    private bool _textSyncPending;
    private DispatcherTimer? _textSyncTimer;
    private IAttachedView? _attachedView;
    private readonly IDisposable _markerDecorationsRegistration;
    private readonly CodeEditorModeContext _modeContext;
    private bool _textFocused;

    static CodeEditor()
    {
        FocusableProperty.OverrideDefaultValue<CodeEditor>(true);
        RegisterInputHandlers();
    }

    /// <summary>Creates an empty plain text editor.</summary>
    public CodeEditor()
        : this(CodeEditorContributions.Contributions, CodeEditorContributions.EditorCommands)
    {
    }

    /// <summary>
    /// Creates an editor with the given contributions and editor commands instead of the built-in ones
    /// (<see cref="CodeEditorContributions"/>); tests use it.
    /// </summary>
    internal CodeEditor(IReadOnlyList<EditorContributionDescription> contributions, IReadOnlyList<EditorCommand> editorCommands)
    {
        EditorFonts.Register();
        _contributionDescriptions = contributions;
        LanguageServices = new LanguageServices();
        foreach (var language in BuiltInLanguages.All)
        {
            language.RegisterPermanent(LanguageServices);
        }

        UpdateTokenTheme();
        ActualThemeVariantChanged += (_, _) => UpdateTokenTheme();
        CommandsRegistry = new CommandsRegistry();
        KeybindingsRegistry = new KeybindingsRegistry(CommandsRegistry);
        CoreCommandsRegistration.Register(CommandsRegistry, KeybindingsRegistry);
        ContextKeyService = new ContextKeyService();
        Model = CreateModel(string.Empty, LanguageIds.PlaintextLanguageId);
        AttachModel(Model);
        _onDidChangeCursorSelection.Add(RaiseCursorEvents);
        MarkerService = new MarkerService();
        MarkerDecorationsService = new MarkerDecorationsService(MarkerService, LanguageConfigurationService);
        _markerDecorationsRegistration = MarkerDecorationsService.AddModel(Model);
        _modeContext = new CodeEditorModeContext(Model, ContextKeyService, LanguageFeatures);
        RegisterEditorCommands(editorCommands);
    }

    /// <summary>The text of the document. Setting it replaces the document and clears the undo history.</summary>
    public string Text
    {
        get
        {
            FlushPendingTextSync();
            return GetValue(TextProperty);
        }
        set => SetValue(TextProperty, value);
    }

    /// <summary>The language of the document, by id or name: its syntax highlighting and its configuration.</summary>
    public string LanguageId
    {
        get => GetValue(LanguageIdProperty);
        set => SetValue(LanguageIdProperty, value);
    }

    /// <summary>Whether the user cannot change the text.</summary>
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>The width of a tab, in spaces; the indent size follows it.</summary>
    public int TabSize
    {
        get => GetValue(TabSizeProperty);
        set => SetValue(TabSizeProperty, value);
    }

    /// <summary>Whether Tab and auto-indent insert spaces instead of tab characters.</summary>
    public bool InsertSpaces
    {
        get => GetValue(InsertSpacesProperty);
        set => SetValue(InsertSpacesProperty, value);
    }

    /// <summary>Whether long lines wrap at the width of the editor.</summary>
    public bool WordWrap
    {
        get => GetValue(WordWrapProperty);
        set => SetValue(WordWrapProperty, value);
    }

    /// <summary>Whether line numbers show left of the text.</summary>
    public bool ShowLineNumbers
    {
        get => GetValue(ShowLineNumbersProperty);
        set => SetValue(ShowLineNumbersProperty, value);
    }

    /// <summary>Whether vertical lines mark the indentation levels, with the one of the block the cursor is in highlighted,
    /// as Monaco's <c>guides.indentation</c> option (default true).</summary>
    public bool ShowIndentGuides
    {
        get => GetValue(ShowIndentGuidesProperty);
        set => SetValue(ShowIndentGuidesProperty, value);
    }

    /// <summary>Whether each problem's message shows at the end of its line, as VS Code's Error Lens does (default true).
    /// The problems are those of the markers the editor's model has (MarkerService).</summary>
    public static readonly StyledProperty<bool> ShowInlineDiagnosticsProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(ShowInlineDiagnostics), true);

    /// <summary>Whether each problem's message shows at the end of its line.</summary>
    public bool ShowInlineDiagnostics
    {
        get => GetValue(ShowInlineDiagnosticsProperty);
        set => SetValue(ShowInlineDiagnosticsProperty, value);
    }

    /// <summary>Whether a zoomed out picture of the document shows at the right edge, with a slider to scroll it.</summary>
    public bool ShowMinimap
    {
        get => GetValue(ShowMinimapProperty);
        set => SetValue(ShowMinimapProperty, value);
    }

    /// <summary>Whether scrolling animates (the wheel, Page Up / Page Down and revealing the cursor).</summary>
    public bool SmoothScrolling
    {
        get => GetValue(SmoothScrollingProperty);
        set => SetValue(SmoothScrollingProperty, value);
    }

    /// <summary>Raised when the user or the program changed the text of the document.</summary>
    public event EventHandler? TextChanged;

    internal TextModel Model { get; private set; }

    internal EditorViewModel? ViewModel { get; private set; }

    internal ViewModelConfiguration? Configuration { get; private set; }

    /// <summary>The languages, their configurations and tokenizers, and the token theme (one set per editor).</summary>
    internal LanguageServices LanguageServices { get; }

    internal LanguageConfigurationService LanguageConfigurationService => LanguageServices.LanguageConfigurationService;

    internal LanguageIdCodec LanguageIdCodec => LanguageServices.LanguageService.Codec;

    /// <summary>The tokenizers the editor's models use; the built-in languages register here.</summary>
    internal TokenizationRegistry<ITokenizationSupport> TokenizationRegistry => LanguageServices.TokenizationRegistry;

    /// <summary>
    /// Runs the model's background tokenization on the UI thread when it is idle (upstream's runWhenGlobalIdle):
    /// Background priority, after input and rendering.
    /// </summary>
    internal static IdleScheduler IdleScheduler { get; } = new(
        static action => PostIdle(action),
        runAfter: static (delay, action) => PostAfter(delay, action));

    internal CommandsRegistry CommandsRegistry { get; }

    internal KeybindingsRegistry KeybindingsRegistry { get; }

    internal ContextKeyService ContextKeyService { get; }

    /// <summary>The language feature providers of the editor's languages (hover, completion, ...; upstream's ILanguageFeaturesService).</summary>
    internal LanguageFeatures LanguageFeatures => LanguageServices.LanguageFeatures;

    /// <summary>The markers (errors, warnings) of documents; the editor shows those of its model's URI as squiggles.</summary>
    internal MarkerService MarkerService { get; }

    /// <summary>Turns the markers of the editor's model into decorations, and decorations back into markers.</summary>
    internal MarkerDecorationsService MarkerDecorationsService { get; }

    /// <summary>How the view draws decoration class names (upstream's decoration CSS rules); features register theirs.</summary>
    internal CodeEditorDecorationStyles DecorationStyles { get; } = new();

    /// <summary>The gutter's columns besides the line numbers (glyph margin, lines decorations, folding).</summary>
    internal CodeEditorGutter Gutter { get; } = new();

    /// <summary>The registration that shows the markers of the editor's model (dispose to stop).</summary>
    internal IDisposable MarkerDecorationsRegistration => _markerDecorationsRegistration;

    /// <summary>The context keys of the model's language and its providers.</summary>
    internal CodeEditorModeContext ModeContext => _modeContext;

    /// <summary>Whether the editor's text has keyboard focus (not a widget in it).</summary>
    internal bool IsTextFocused => _textFocused;

    /// <summary>The editor's view (null before the template is applied).</summary>
    internal CodeEditorView? View => _view;

    /// <summary>The canvas over the view for what the features show, such as the completion list (null before the template is applied).</summary>
    internal Canvas? Overlay => _overlay;

    /// <summary>The completion list of the editor's suggest contribution (null before the template is applied).</summary>
    internal SuggestWidget? SuggestWidget => _suggestWidget;

    /// <summary>Binds <paramref name="key"/> to the editor's context key service, for a feature to set as its state changes.</summary>
    internal IContextKey<T> CreateContextKey<T>(RawContextKey<T> key) => key.BindTo(ContextKeyService);

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        DisposeContributions();
        _view?.Detach();
        // The screen reader's live regions live in the template's panel (CodeEditor.Accessibility.cs).
        _aria.AttachTo(e.NameScope.Find<Panel>(PartAriaHost));
        _overlay = e.NameScope.Find<Canvas>(PartOverlay);
        _suggestWidget = e.NameScope.Find<SuggestWidget>(PartSuggestWidget);
        _view = e.NameScope.Find<CodeEditorView>(PartView);
        _view?.Attach(this);
        _view?.AttachScrollBars(e.NameScope.Find<ScrollBar>(PartVerticalScrollBar), e.NameScope.Find<ScrollBar>(PartHorizontalScrollBar));
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        InitializeContributions();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _textSyncTimer?.Stop();
        DisposeContributions();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty || change.Property == BackgroundProperty)
        {
            UpdateTokenTheme();
        }

        if (change.Property == TextProperty && !_syncingText)
        {
            _textSyncPending = false;
            _textSyncTimer?.Stop();
            Model.SetValue(change.GetNewValue<string>() ?? string.Empty);
        }
        else if (change.Property == LanguageIdProperty)
        {
            var languageId = ResolveLanguageId(change.GetNewValue<string>());
            LanguageIdCodec.Register(languageId);
            Model.SetLanguage(languageId);
        }
        else if (change.Property == TabSizeProperty || change.Property == InsertSpacesProperty)
        {
            Model.UpdateOptions(new TextModelUpdateOptions { TabSize = TabSize, IndentSizeIsTabSize = true, InsertSpaces = InsertSpaces });
        }
        else if (change.Property == IsReadOnlyProperty)
        {
            _view?.UpdateConfiguration();
            OnReadOnlyChanged();
        }
        else if (change.Property == WordWrapProperty || change.Property == SmoothScrollingProperty || change.Property == ShowMinimapProperty)
        {
            _view?.UpdateConfiguration();
        }
        else if (change.Property == ShowLineNumbersProperty)
        {
            _view?.InvalidateVisual();
        }
        else if (change.Property == ShowIndentGuidesProperty)
        {
            _view?.InvalidateLayers(CodeEditorLayers.Background);
        }
        else if (change.Property == ShowInlineDiagnosticsProperty)
        {
            _view?.InvalidateLayers(CodeEditorLayers.Decorations);
        }
    }

    // A language id, or a language's name or alias (C#, JavaScript, ...); an unknown name is taken as an id.
    private string ResolveLanguageId(string? languageIdOrName)
    {
        if (string.IsNullOrEmpty(languageIdOrName))
        {
            return LanguageIds.PlaintextLanguageId;
        }

        var languages = LanguageServices.LanguageService;
        return languages.IsRegisteredLanguageId(languageIdOrName)
            ? languageIdOrName
            : languages.GetLanguageIdByLanguageName(languageIdOrName) ?? languageIdOrName;
    }

    /// <summary>
    /// The token colors: Monaco's light or dark theme (vs, vs-dark) after the editor's appearance, extended with
    /// VS Code Light+/Dark+ semantic token rules for connected language servers and the editor's own foreground and
    /// background as the default token colors, so that untokenized text matches the rest of the application.
    /// </summary>
    private void UpdateTokenTheme()
    {
        var isDark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Foreground is ISolidColorBrush { Color: var foreground })
        {
            colors["editor.foreground"] = ToHex(foreground);
        }

        if (Background is ISolidColorBrush { Color: var background } && background.A == 255)
        {
            colors["editor.background"] = ToHex(background);
        }

        var themes = LanguageServices.ThemeService;
        themes.DefineTheme(TokenThemeName, new StandaloneThemeData(
            isDark ? StandaloneTheme.VsDarkThemeName : StandaloneTheme.VsLightThemeName,
            Inherit: true,
            Rules: isDark ? s_darkSemanticTokenRules : s_lightSemanticTokenRules,
            Colors: colors));
        themes.SetTheme(TokenThemeName);
    }

    /// <summary>The name the editor's token theme is defined under in the theme service: it follows the editor's colors.</summary>
    private const string TokenThemeName = "yuri-rider";

    // Standard LSP semantic token rules layered over vs-dark / vs (VS Code Dark+ / Light+ palette).
    private static readonly TokenThemeRule[] s_darkSemanticTokenRules =
    [
        new("namespace") { Foreground = "4EC9B0" },
        new("type") { Foreground = "4EC9B0" },
        new("class") { Foreground = "4EC9B0" },
        new("struct") { Foreground = "86C691" },
        new("interface") { Foreground = "B8D7A3" },
        new("enum") { Foreground = "B8D7A3" },
        new("typeParameter") { Foreground = "B8D7A3" },
        new("function") { Foreground = "DCDCAA" },
        new("method") { Foreground = "DCDCAA" },
        new("macro") { Foreground = "569CD6" },
        new("variable") { Foreground = "9CDCFE" },
        new("variable.readonly") { Foreground = "4FC1FF" },
        new("variable.defaultLibrary") { Foreground = "4EC9B0" },
        new("parameter") { Foreground = "9CDCFE" },
        new("property") { Foreground = "9CDCFE" },
        new("property.readonly") { Foreground = "4FC1FF" },
        new("enumMember") { Foreground = "4FC1FF" },
        new("event") { Foreground = "DCDCAA" },
        new("decorator") { Foreground = "DCDCAA" },
        new("modifier") { Foreground = "569CD6" },
        new("controlKeyword") { Foreground = "C586C0" },
        new("*.deprecated") { FontStyle = "strikethrough" },
    ];

    private static readonly TokenThemeRule[] s_lightSemanticTokenRules =
    [
        new("namespace") { Foreground = "267F99" },
        new("type") { Foreground = "267F99" },
        new("class") { Foreground = "267F99" },
        new("struct") { Foreground = "267F99" },
        new("interface") { Foreground = "267F99" },
        new("enum") { Foreground = "267F99" },
        new("typeParameter") { Foreground = "267F99" },
        new("function") { Foreground = "795E26" },
        new("method") { Foreground = "795E26" },
        new("macro") { Foreground = "0000FF" },
        new("variable") { Foreground = "001080" },
        new("variable.readonly") { Foreground = "0070C1" },
        new("variable.defaultLibrary") { Foreground = "267F99" },
        new("parameter") { Foreground = "001080" },
        new("property") { Foreground = "001080" },
        new("property.readonly") { Foreground = "0070C1" },
        new("enumMember") { Foreground = "0070C1" },
        new("event") { Foreground = "795E26" },
        new("decorator") { Foreground = "795E26" },
        new("modifier") { Foreground = "0000FF" },
        new("controlKeyword") { Foreground = "AF00DB" },
        new("*.deprecated") { FontStyle = "strikethrough" },
    ];

    private static string ToHex(Color color) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}");

    private TextModel CreateModel(string text, string languageId)
    {
        LanguageIdCodec.Register(languageId);
        // the indent size follows the tab size (Monaco's editor option indentSize: 'tabSize')
        var options = TextModel.DefaultCreationOptions with { TabSize = TabSize, IndentSize = null, InsertSpaces = InsertSpaces };
        return new TextModel(
            text, languageId, options, new UndoRedoService(new NoDialogs(), new NoNotifications()), null, LanguageIdCodec,
            TokenizationRegistry, IdleScheduler);
    }

    private void AttachModel(TextModel model)
    {
        model.DidChangeContent += OnModelContentChanged;
        model.DidChangeLanguage += OnModelLanguageChanged;
    }

    private void OnModelContentChanged(ModelContentChangedEvent e)
    {
        // Small documents keep immediate TextProperty sync; large documents coalesce materialization so rapid typing
        // does not copy megabytes of text on every keystroke, while the Text getter still flushes synchronously on read.
        if (Model.GetValueLength() <= ImmediateTextSyncLengthLimit)
        {
            SyncTextPropertyFromModel();
        }
        else
        {
            _textSyncPending = true;
            SchedulePendingTextSync();
        }

        UpdateUndoRedoState();
        TextChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SyncTextPropertyFromModel()
    {
        _textSyncPending = false;
        _textSyncTimer?.Stop();
        _syncingText = true;
        try
        {
            SetCurrentValue(TextProperty, Model.GetValue());
        }
        finally
        {
            _syncingText = false;
        }
    }

    private void FlushPendingTextSync()
    {
        if (_textSyncPending)
        {
            SyncTextPropertyFromModel();
        }
    }

    private void SchedulePendingTextSync()
    {
        if (_textSyncTimer is null)
        {
            _textSyncTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) =>
            {
                _textSyncTimer?.Stop();
                FlushPendingTextSync();
            });
        }
        else
        {
            _textSyncTimer.Stop();
        }

        _textSyncTimer.Start();
    }

    /// <summary>Creates the view model for the view's layout (called by the view when it knows its size and font).</summary>
    internal EditorViewModel CreateViewModel(ViewModelOptions options, Func<Action, IDisposable> scheduleAtNextAnimationFrame)
    {
        DisposeViewModel();
        Configuration = new ViewModelConfiguration(options);
        // CodeEditorWidget._attachModel: the model learns the view's visible lines through the attached view
        _attachedView = Model.OnBeforeAttached();
        // the bracket pairs part brings the colorized bracket decorations (upstream: created with the model)
        Model.GetBracketPairs(LanguageConfigurationService);
        ViewModel = new EditorViewModel(
            _editorId,
            Configuration,
            Model,
            s_sharedLineBreaksFactory,
            s_sharedLineBreaksFactory,
            scheduleAtNextAnimationFrame,
            LanguageConfigurationService,
            _attachedView);
        return ViewModel;
    }

    /// <summary>
    /// Called by the view once a new view model is set up: relays its events, puts the view zones into it and creates
    /// the contributions (the first time).
    /// </summary>
    internal void OnViewModelReady()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        RelayViewModelEvents(viewModel);
        if (VisualRoot is not null)
        {
            InitializeContributions();
        }

        // What was asked for while there was no view model (an editor that was not shown yet): the cursor's place,
        // and what was to be seen of the text.
        if (_pendingSelections is { } selections)
        {
            _pendingSelections = null;
            viewModel.SetSelections("api", selections);
        }

        // A range waits for the view's size as well: the view has its template by now, but not its first layout.
        RevealPending();
    }

    /// <summary>
    /// Reveals the range that waited for a view model, once the view has its size (its first layout, or the one
    /// after a font change). At a height of 0 the range would land at the top of the view. It is scrolled to at once:
    /// a document opened by go to definition shows the place it opened at from its first frame.
    /// </summary>
    internal void RevealPending()
    {
        if (_pendingReveal is { } reveal && ViewModel is not null && _view is { Bounds.Height: > 0 })
        {
            _pendingReveal = null;
            RevealRange(reveal.Range, reveal.Type, ScrollType.Immediate, reveal.Horizontal);
        }
    }

    internal void DisposeViewModel()
    {
        UnrelayViewModelEvents();
        ViewModel?.Dispose();
        ViewModel = null;
        Configuration = null;
        if (_attachedView is { } attachedView)
        {
            _attachedView = null;
            Model.OnBeforeDetached(attachedView);
        }
    }

    private static IDisposable PostIdle(Action action)
    {
        var operation = Dispatcher.UIThread.InvokeAsync(action, DispatcherPriority.Background);
        return new CancelOperation(operation);
    }

    private static IDisposable PostAfter(TimeSpan delay, Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            var timer = new DispatcherTimer(delay, DispatcherPriority.Background, (sender, _) =>
            {
                ((DispatcherTimer)sender!).Stop();
                action();
            });
            timer.Start();
            return new StopTimer(timer);
        }

        var deferred = new DeferredTimer();
        Dispatcher.UIThread.Post(() => deferred.Start(delay, action), DispatcherPriority.Background);
        return deferred;
    }

    private sealed class CancelOperation(DispatcherOperation operation) : IDisposable
    {
        public void Dispose() => operation.Abort();
    }

    private sealed class StopTimer(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }

    private sealed class DeferredTimer : IDisposable
    {
        private readonly object _gate = new();
        private DispatcherTimer? _timer;
        private bool _disposed;

        public void Start(TimeSpan delay, Action action)
        {
            DispatcherTimer timer;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                timer = new DispatcherTimer(delay, DispatcherPriority.Background, (sender, _) =>
                {
                    ((DispatcherTimer)sender!).Stop();
                    action();
                });
                _timer = timer;
            }

            timer.Start();
        }

        public void Dispose()
        {
            DispatcherTimer? timer;
            lock (_gate)
            {
                _disposed = true;
                timer = _timer;
                _timer = null;
            }

            if (timer is not null)
            {
                if (Dispatcher.UIThread.CheckAccess())
                {
                    timer.Stop();
                }
                else
                {
                    Dispatcher.UIThread.Post(timer.Stop, DispatcherPriority.Background);
                }
            }
        }
    }

    private sealed class NoDialogs : IUndoRedoDialogService
    {
        public ValueTask<UndoChoice> PromptAsync(UndoRedoPromptOptions options) => ValueTask.FromResult(UndoChoice.All);

        public ValueTask<bool> ConfirmAsync(UndoRedoConfirmOptions options) => ValueTask.FromResult(true);
    }

    private sealed class NoNotifications : IUndoRedoNotificationService
    {
        public void Warn(string message)
        {
        }

        public void Error(Exception error)
        {
        }
    }
}

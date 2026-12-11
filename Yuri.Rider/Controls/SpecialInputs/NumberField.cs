// Ported from TKCode.Arc (src/TKCode.Arc/SpecialInputs/NumberField/NumberField.cs), MIT license. Differences from upstream:
// - NullableValue, NullableValueChanged and its arguments are not here (the value is never null), so the empty state, :empty
//   and PART_Placeholder are gone with them (FieldTextBox.Placeholder stays for Arc's API).
// - IsScrubEnabled and the label scrub are not here: no DragTracker, no RubberBand, and no :scrub, :scrub-hover or :scrubbing.
// - Prefix, Suffix, PrefixFormatter and SuffixFormatter are not here, so the limit note reads "Max 40" and the value text
//   "40", where Arc would add the field's prefix and suffix. The direction of the last change, which only the affixes
//   animated with, is no longer tracked.
// - Label, Description and the message rows are not here (the window draws its own label column): no PART_Label,
//   PART_Description, PART_Error, FieldLayout, FieldLabel or FieldMessage. The head row holds the limit note only and is
//   shown only while the note is shown, which is what Arc does for a field without a label; the rows are stacked by a
//   StackPanel. The steppers are named "Decrease" and "Increase" (Arc appends the label).
// - Arc's default context menu (TextContextMenu, IsDefaultContextMenuEnabled) is not here.
// - Arc's FormFieldHost help text is replaced by AutomationProperties.HelpText: a typed value past a limit joins the help
//   text the app gave the field, and leaves it again.
// - Motion is the app's (Yuri.Rider.Motion): MotionPolicy decides for ArcMotion. The app has no motion-level pseudo-classes,
//   so the limit tint of reduced motion is selected by :limit-tint, which the code sets with the strain.
// - The hooks Arc's tests read (HoldTick, HoldInterval, LimitNoteText, WarnNote, ValueGroup) are not here.
// - StyleKeyOverride is typeof(NumberField), so the theme of Avalonia's TextBox does not reach it.

using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>The limit a <see cref="NumberField"/> limit note talks about (Arc <c>"min" | "max"</c>).</summary>
public enum NumberFieldLimitEdge
{
    /// <summary>The <see cref="NumberField.Minimum"/>.</summary>
    Minimum,

    /// <summary>The <see cref="NumberField.Maximum"/>.</summary>
    Maximum
}

/// <summary>What changed a <see cref="NumberField"/> value.</summary>
public enum NumberFieldChangeSource
{
    /// <summary>Code set <see cref="NumberField.Value"/> (or called <see cref="NumberField.StepUp"/> / <see cref="NumberField.StepDown"/>).</summary>
    Programmatic,

    /// <summary>A stepper: a pointer press or hold, or a keyboard / assistive activation.</summary>
    Button,

    /// <summary>ArrowUp / ArrowDown / PageUp / PageDown (held keys repeat), Home or End.</summary>
    Key,

    /// <summary>The mouse wheel over the focused field (extension; Arc has none).</summary>
    Wheel,

    /// <summary>Typing: a valid draft applied live, a committed draft, Escape, or an assistive value.</summary>
    Type
}

/// <summary>Arguments of <see cref="NumberField.ValueChanged"/>.</summary>
public sealed class NumberFieldValueChangedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments.</summary>
    /// <param name="routedEvent">The event being raised.</param>
    /// <param name="oldValue">The value before the change.</param>
    /// <param name="newValue">The value after the change.</param>
    /// <param name="source">What changed it.</param>
    public NumberFieldValueChangedEventArgs(RoutedEvent routedEvent, decimal oldValue, decimal newValue, NumberFieldChangeSource source)
        : base(routedEvent)
    {
        OldValue = oldValue;
        NewValue = newValue;
        ChangeSource = source;
    }

    /// <summary>The value before the change.</summary>
    public decimal OldValue { get; }

    /// <summary>The value after the change.</summary>
    public decimal NewValue { get; }

    /// <summary>What changed it (named so it does not hide <see cref="RoutedEventArgs.Source"/>, the raising element).</summary>
    public NumberFieldChangeSource ChangeSource { get; }
}

/// <summary>
/// Arc number field: a bounded number with clear increment controls. The value rolls like an odometer, the steppers
/// and ArrowUp / ArrowDown repeat and speed up while held, Shift, PageUp and PageDown take large steps, Home and End
/// jump to the limits. Typing edits a plain draft that applies live while valid and commits on Enter, blur or the next
/// step (snapped to the step grid and clamped). A press past a limit strains the value toward it, shakes the refused
/// stepper and names the limit in a note above the shell ("Max 10").
/// <code>&lt;controls:NumberField Minimum="1" Maximum="10" Value="{Binding Seats, Mode=TwoWay}" /&gt;</code>
/// </summary>
/// <remarks>
/// The control is the draft editor (an Avalonia <see cref="TextBox"/>): its text is drawn only while a draft is open,
/// otherwise it draws just the caret and selection over the rolling digits. Read <see cref="Value"/>,
/// not <c>Text</c>.
/// </remarks>
[TemplatePart(HeadPart, typeof(Control))]
[TemplatePart(LimitNotePart, typeof(NumberFieldLimitNote))]
[TemplatePart(DecreaseButtonPart, typeof(FieldIconButton))]
[TemplatePart(IncreaseButtonPart, typeof(FieldIconButton))]
[TemplatePart(ValueGroupPart, typeof(NumberFieldValueGroup))]
[TemplatePart(DigitsPart, typeof(RollingDigits))]
[TemplatePart(LiveRegionPart, typeof(SpecialInputsLiveRegion))]
[PseudoClasses(EditingPseudoClass, WarnPseudoClass, StrainPseudoClass, StrainMaxPseudoClass, StrainMinPseudoClass,
    AtMaxPseudoClass, AtMinPseudoClass, DecreasePressedPseudoClass, IncreasePressedPseudoClass, LimitTintPseudoClass,
    SizedPseudoClass)]
public class NumberField : FieldTextBox
{
    /// <summary>The row above the shell that holds the limit note.</summary>
    public const string HeadPart = "PART_Head";

    /// <summary>The limit note ("Max 10").</summary>
    public const string LimitNotePart = "PART_LimitNote";

    /// <summary>The minus stepper.</summary>
    public const string DecreaseButtonPart = "PART_DecreaseButton";

    /// <summary>The plus stepper.</summary>
    public const string IncreaseButtonPart = "PART_IncreaseButton";

    /// <summary>The group that holds the number and the editor over it.</summary>
    public const string ValueGroupPart = "PART_ValueGroup";

    /// <summary>The rolling digits of the number.</summary>
    public const string DigitsPart = "PART_Digits";

    /// <summary>The hidden live region that announces changes.</summary>
    public const string LiveRegionPart = "PART_LiveRegion";

    /// <summary>A draft is open (the typed text replaces the rolling digits).</summary>
    public const string EditingPseudoClass = ":editing";

    /// <summary>A typed value is past a limit (calm warning tint on the shell).</summary>
    public const string WarnPseudoClass = ":warn";

    /// <summary>A press just met a limit (420ms; <c>:strain-max</c> / <c>:strain-min</c> name the edge).</summary>
    public const string StrainPseudoClass = ":strain";

    /// <summary>The press that met a limit was at the maximum.</summary>
    public const string StrainMaxPseudoClass = ":strain-max";

    /// <summary>The press that met a limit was at the minimum.</summary>
    public const string StrainMinPseudoClass = ":strain-min";

    /// <summary>
    /// A press just met a limit and motion is not full: the number takes the limit color instead of kicking (Arc selects
    /// this with <c>:strain:not(:motion-full)</c>; the app has no motion-level pseudo-classes).
    /// </summary>
    public const string LimitTintPseudoClass = ":limit-tint";

    /// <summary>The shown value sits at the maximum / minimum (the stepper dims but stays pressable).</summary>
    public const string AtMaxPseudoClass = ":at-max";

    /// <inheritdoc cref="AtMaxPseudoClass" />
    public const string AtMinPseudoClass = ":at-min";

    /// <summary>A stepper is held with a pointer.</summary>
    public const string DecreasePressedPseudoClass = ":decrease-pressed";

    /// <inheritdoc cref="DecreasePressedPseudoClass" />
    public const string IncreasePressedPseudoClass = ":increase-pressed";

    /// <summary>An explicit <c>Width</c> is set: the shell and head stretch to it instead of the per-size width.</summary>
    public const string SizedPseudoClass = ":sized";

    /// <summary>Before a held stepper or key repeats for the first time (Arc: 400ms).</summary>
    private const int HoldDelay = 400;

    /// <summary>The shortest delay between two repeats of a hold (Arc: 40ms).</summary>
    private const int HoldFastest = 40;

    /// <summary>The delay between two pushes of a hold that is held into a limit (Arc: 240ms).</summary>
    private const int LimitPush = 240;

    /// <summary>How long the limit note stays after a press met a limit (Arc: 1.5s).</summary>
    private const int LimitHintMilliseconds = 1500;

    /// <summary>How long a typed value under the minimum waits before it warns (Arc: 700ms).</summary>
    private const int UnderWarnMilliseconds = 700;

    /// <summary>How long the strain state lasts (Arc: 420ms).</summary>
    private const int StrainMilliseconds = 420;

    /// <summary>Presses at a limit this close together push a little further each (Arc: 700ms).</summary>
    private const int PushWindow = 700;

    /// <summary>How much each push of a row adds to the kick (Arc: 0.22).</summary>
    private const double PushGain = 0.22;

    /// <summary>The most pushes of a row that still add to the kick (Arc: 4).</summary>
    private const int PushCap = 4;

    /// <summary>The kick of a first push at a limit, in px/s (Arc: 130).</summary>
    private const double BumpVelocity = 130;

    /// <summary>The culture fields format with unless one is set (Arc's default, never the current culture).</summary>
    private static readonly CultureInfo s_defaultCulture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>The clock the pushes at a limit are timed with.</summary>
    private static readonly Stopwatch s_clock = Stopwatch.StartNew();

    /// <summary>The value (two-way). Arc's <c>value</c> / <c>onValueChange</c>.</summary>
    public static readonly StyledProperty<decimal> ValueProperty =
        AvaloniaProperty.Register<NumberField, decimal>(nameof(Value), 0m, defaultBindingMode: BindingMode.TwoWay, enableDataValidation: true);

    /// <summary>Lower limit and step-grid origin (default 0).</summary>
    public static readonly StyledProperty<decimal> MinimumProperty =
        AvaloniaProperty.Register<NumberField, decimal>(nameof(Minimum), 0m);

    /// <summary>Upper limit (default 9007199254740991, Arc's <c>Number.MAX_SAFE_INTEGER</c>).</summary>
    public static readonly StyledProperty<decimal> MaximumProperty =
        AvaloniaProperty.Register<NumberField, decimal>(nameof(Maximum), NumberFieldNumbers.MaxSafeInteger);

    /// <summary>One step (default 1; zero or less counts as 1). Its precision sets the default fraction digits.</summary>
    public static readonly StyledProperty<decimal> StepProperty =
        AvaloniaProperty.Register<NumberField, decimal>(nameof(Step), 1m);

    /// <summary>PageUp, PageDown and Shift with an arrow move this far (default ten steps).</summary>
    public static readonly StyledProperty<decimal?> LargeStepProperty =
        AvaloniaProperty.Register<NumberField, decimal?>(nameof(LargeStep));

    /// <summary>Formatting and parsing culture (Arc <c>locale</c>, default en-US, never the current culture).</summary>
    public static readonly StyledProperty<CultureInfo> CultureProperty =
        AvaloniaProperty.Register<NumberField, CultureInfo>(nameof(Culture), s_defaultCulture);

    /// <summary>Fewest fraction digits shown (default: the precision of <see cref="Step"/> and <see cref="Minimum"/>).</summary>
    public static readonly StyledProperty<int?> MinimumFractionDigitsProperty =
        AvaloniaProperty.Register<NumberField, int?>(nameof(MinimumFractionDigits));

    /// <summary>Most fraction digits shown (default: the precision of <see cref="Step"/> and <see cref="Minimum"/>).</summary>
    public static readonly StyledProperty<int?> MaximumFractionDigitsProperty =
        AvaloniaProperty.Register<NumberField, int?>(nameof(MaximumFractionDigits));

    /// <summary>Group separators in the display (default true).</summary>
    public static readonly StyledProperty<bool> UseGroupingProperty =
        AvaloniaProperty.Register<NumberField, bool>(nameof(UseGrouping), true);

    /// <summary>Shows the limit note above the shell when a press meets a limit or a typed value passes one.</summary>
    public static readonly StyledProperty<bool> IsLimitHintEnabledProperty =
        AvaloniaProperty.Register<NumberField, bool>(nameof(IsLimitHintEnabled), true);

    /// <summary>Writes the limit note (default <c>"Max 10"</c> / <c>"Min 1"</c>).</summary>
    public static readonly StyledProperty<Func<NumberFieldLimitEdge, decimal, string>?> LimitHintFormatterProperty =
        AvaloniaProperty.Register<NumberField, Func<NumberFieldLimitEdge, decimal, string>?>(nameof(LimitHintFormatter));

    /// <summary>Accessible name of the plus stepper (default "Increase", Arc reads "Increase Seats" with a label).</summary>
    public static readonly StyledProperty<string> IncreaseTextProperty =
        AvaloniaProperty.Register<NumberField, string>(nameof(IncreaseText), "Increase");

    /// <summary>Accessible name of the minus stepper (default "Decrease").</summary>
    public static readonly StyledProperty<string> DecreaseTextProperty =
        AvaloniaProperty.Register<NumberField, string>(nameof(DecreaseText), "Decrease");

    /// <summary>Raised after every real change of <see cref="Value"/> (never during template application).</summary>
    public static readonly RoutedEvent<NumberFieldValueChangedEventArgs> ValueChangedEvent =
        RoutedEvent.Register<NumberField, NumberFieldValueChangedEventArgs>(nameof(ValueChanged), RoutingStrategies.Bubble);

    /// <inheritdoc cref="ValueProperty" />
    public decimal Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <inheritdoc cref="MinimumProperty" />
    public decimal Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <inheritdoc cref="MaximumProperty" />
    public decimal Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <inheritdoc cref="StepProperty" />
    public decimal Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <inheritdoc cref="LargeStepProperty" />
    public decimal? LargeStep
    {
        get => GetValue(LargeStepProperty);
        set => SetValue(LargeStepProperty, value);
    }

    /// <inheritdoc cref="CultureProperty" />
    public CultureInfo Culture
    {
        get => GetValue(CultureProperty);
        set => SetValue(CultureProperty, value);
    }

    /// <inheritdoc cref="MinimumFractionDigitsProperty" />
    public int? MinimumFractionDigits
    {
        get => GetValue(MinimumFractionDigitsProperty);
        set => SetValue(MinimumFractionDigitsProperty, value);
    }

    /// <inheritdoc cref="MaximumFractionDigitsProperty" />
    public int? MaximumFractionDigits
    {
        get => GetValue(MaximumFractionDigitsProperty);
        set => SetValue(MaximumFractionDigitsProperty, value);
    }

    /// <inheritdoc cref="UseGroupingProperty" />
    public bool UseGrouping
    {
        get => GetValue(UseGroupingProperty);
        set => SetValue(UseGroupingProperty, value);
    }

    /// <inheritdoc cref="IsLimitHintEnabledProperty" />
    public bool IsLimitHintEnabled
    {
        get => GetValue(IsLimitHintEnabledProperty);
        set => SetValue(IsLimitHintEnabledProperty, value);
    }

    /// <inheritdoc cref="LimitHintFormatterProperty" />
    public Func<NumberFieldLimitEdge, decimal, string>? LimitHintFormatter
    {
        get => GetValue(LimitHintFormatterProperty);
        set => SetValue(LimitHintFormatterProperty, value);
    }

    /// <inheritdoc cref="IncreaseTextProperty" />
    public string IncreaseText
    {
        get => GetValue(IncreaseTextProperty);
        set => SetValue(IncreaseTextProperty, value);
    }

    /// <inheritdoc cref="DecreaseTextProperty" />
    public string DecreaseText
    {
        get => GetValue(DecreaseTextProperty);
        set => SetValue(DecreaseTextProperty, value);
    }

    /// <summary>Raised after every real change of <see cref="Value"/>.</summary>
    public event EventHandler<NumberFieldValueChangedEventArgs>? ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    /// <summary>The value as read aloud: the formatted number, without prefix or suffix (Arc <c>aria-valuetext</c>).</summary>
    public string ValueText => FormatValue(Value);

    /// <summary>True while a typed draft is open.</summary>
    public bool IsEditing => _editing;

    /// <summary>The parts of the field a pointer can be over.</summary>
    private enum Region
    {
        /// <summary>Anywhere else: outside the shell, or on the note above it.</summary>
        Other,

        /// <summary>The minus stepper.</summary>
        Decrease,

        /// <summary>The plus stepper.</summary>
        Increase,

        /// <summary>The number, where a press focuses the editor and selects it.</summary>
        Value,

        /// <summary>The editor over the number, where a press places the caret.</summary>
        Editor
    }

    /// <summary>True while the field itself writes <c>Text</c>, so that change is not read as a draft.</summary>
    private bool _syncingText;

    /// <summary>True while a typed draft is open.</summary>
    private bool _editing;

    /// <summary>The value before the draft was opened, which Escape goes back to.</summary>
    private decimal _editStart;

    /// <summary>True once a typed value under the minimum has waited long enough to warn.</summary>
    private bool _underWarn;

    /// <summary>The edge a press last met (1 the maximum, -1 the minimum, 0 none): the note names it for 1.5s.</summary>
    private int _pushed;

    /// <summary>The source of the change being made, so the event raised inside it can name it.</summary>
    private NumberFieldChangeSource? _pendingSource;

    /// <summary>True while the stripping of pasted text is waiting to run.</summary>
    private bool _sanitizePending;

    /// <summary>The pushes at a limit so far: the edge, how many in a row, and when the last one was.</summary>
    private (int Edge, int Count, long At) _effort;

    /// <summary>The timer of a held stepper or key, which repeats the step.</summary>
    private DispatcherTimer? _holdTimer;

    /// <summary>Which way the hold steps: 1 up, -1 down, 0 none.</summary>
    private int _holdToward;

    /// <summary>How many steps one repeat of the hold takes (a large step when Shift or a page key started it).</summary>
    private long _holdSteps;

    /// <summary>What started the hold, which every step it takes reports.</summary>
    private NumberFieldChangeSource _holdSource;

    /// <summary>How many repeats ran, which sets how fast the next one comes.</summary>
    private int _holdCount;

    /// <summary>Which stepper is held (-1 the minus one, 1 the plus one, 0 none).</summary>
    private int _pressedSide;

    /// <summary>The pointer that holds a stepper; only that pointer's moves and releases end the hold.</summary>
    private IPointer? _holdPointer;

    /// <summary>The step keys that are down, so the platform's auto-repeat of a held key does not step again.</summary>
    private readonly HashSet<Key> _keysDown = new();

    /// <summary>The wheel notches turned since the last step, so a fraction of a notch does not step.</summary>
    private double _wheel;

    /// <summary>The timer that takes the limit note away 1.5s after a push.</summary>
    private DispatcherTimer? _pushedTimer;

    /// <summary>The timer that lets a typed value under the minimum wait before it warns.</summary>
    private DispatcherTimer? _underTimer;

    /// <summary>The timer that ends the strain state after 420ms.</summary>
    private DispatcherTimer? _strainTimer;

    /// <summary>The help text the app gave the field; the warn note is joined to it, and it is given back after.</summary>
    private string? _helpText;

    /// <summary>True while a typed value past a limit is written into the help text.</summary>
    private bool _warnNoteApplied;

    /// <summary>True while the field writes the help text, so its own change is not read as the app's.</summary>
    private bool _writingHelpText;

    /// <summary>The row above the shell, which holds the limit note.</summary>
    private Control? _head;

    /// <summary>The limit note.</summary>
    private NumberFieldLimitNote? _note;

    /// <summary>The minus stepper.</summary>
    private FieldIconButton? _decrease;

    /// <summary>The plus stepper.</summary>
    private FieldIconButton? _increase;

    /// <summary>The glyph of the minus stepper, which sinks and shakes.</summary>
    private NumberFieldStepGlyph? _decreaseGlyph;

    /// <summary>The glyph of the plus stepper, which sinks and shakes.</summary>
    private NumberFieldStepGlyph? _increaseGlyph;

    /// <summary>The group that holds the number and the editor over it, which kicks when a press is refused.</summary>
    private NumberFieldValueGroup? _group;

    /// <summary>The rolling digits of the number.</summary>
    private RollingDigits? _digits;

    /// <summary>The editor over the number (the caret and the selection over the digits).</summary>
    private TextPresenter? _editor;

    /// <summary>The hidden live region that announces changes.</summary>
    private SpecialInputsLiveRegion? _live;

    /// <summary>Creates a number field.</summary>
    public NumberField()
    {
        // Steppers keep focus where it was and presses outside the editor never place a caret (Arc prevents the
        // mousedown default); handled in the tunnel so the focus manager never sees them.
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnPreviewPointerReleased, RoutingStrategies.Tunnel);
        SyncText();
    }

    /// <summary>Avalonia's <c>TextBox</c> styles every subclass as a <c>TextBox</c>; this has its own theme.</summary>
    protected override Type StyleKeyOverride => typeof(NumberField);

    // ---- Number model -------------------------------------------------------------------------------------------

    /// <summary>The step a press takes: <see cref="Step"/>, or 1 when it is zero or negative.</summary>
    internal decimal EffectiveStep => Step > 0 ? Step : 1m;

    /// <summary>The step PageUp, PageDown and Shift with an arrow take: <see cref="LargeStep"/>, or ten steps.</summary>
    internal decimal EffectiveLargeStep => LargeStep ?? EffectiveStep * 10;

    /// <summary>The culture fields format with: <see cref="Culture"/>, or Arc's default.</summary>
    private CultureInfo EffectiveCulture => Culture ?? s_defaultCulture;

    /// <summary>The culture's group separator.</summary>
    private string GroupSeparator => EffectiveCulture.NumberFormat.NumberGroupSeparator;

    /// <summary>The culture's decimal separator.</summary>
    private string DecimalSeparator => EffectiveCulture.NumberFormat.NumberDecimalSeparator;

    /// <summary>The fraction digits the step and the minimum have between them.</summary>
    private int Decimals => Math.Max(NumberFieldNumbers.DecimalsOf(EffectiveStep), NumberFieldNumbers.DecimalsOf(Minimum));

    /// <summary>The fewest fraction digits shown.</summary>
    private int MinFraction => Math.Clamp(MinimumFractionDigits ?? Decimals, 0, 28);

    /// <summary>The most fraction digits shown.</summary>
    private int MaxFraction => Math.Clamp(Math.Max(MinFraction, MaximumFractionDigits ?? Decimals), 0, 28);

    /// <summary>The value brought back between the minimum and the maximum.</summary>
    private decimal Clamp(decimal value) => Math.Min(Maximum, Math.Max(Minimum, value));

    /// <summary>The value snapped to the step grid that starts at the minimum.</summary>
    private decimal Snap(decimal value) => NumberFieldNumbers.Snap(value, Minimum, EffectiveStep, Decimals);

    /// <summary>The value so many steps from <paramref name="from"/> along the grid (an off-grid value first reaches the next line).</summary>
    private decimal StepFrom(decimal from, long steps) => NumberFieldNumbers.StepFrom(from, steps, Minimum, EffectiveStep, Decimals);

    /// <summary>The number a draft text holds, or null when it holds none.</summary>
    private decimal? Parse(string? text) => NumberFieldNumbers.Parse(text, GroupSeparator, DecimalSeparator);

    /// <summary>Formats a value with this field's culture, fraction digits and grouping (no prefix or suffix).</summary>
    public string FormatValue(decimal value)
        => NumberFieldNumbers.Format(value, EffectiveCulture, MinFraction, MaxFraction, UseGrouping);

    /// <summary>The value on display: the typed draft while it parses, else <see cref="Value"/>.</summary>
    private decimal Shown => _editing && Parse(Text) is { } typed ? typed : Value;

    /// <summary>1 / -1 while a typed draft is past the maximum / (after 700ms) under the minimum, else 0.</summary>
    private int Outside()
    {
        if (!_editing || Parse(Text) is not { } typed)
        {
            return 0;
        }
        if (typed > Maximum)
        {
            return 1;
        }
        return typed < Minimum && _underWarn ? -1 : 0;
    }

    // ---- Public actions -----------------------------------------------------------------------------------------

    /// <summary>Commits an open draft and moves one step up (quietly: no strain, no announcement).</summary>
    public void StepUp() => StepProgrammatic(1);

    /// <summary>Commits an open draft and moves one step down (quietly: no strain, no announcement).</summary>
    public void StepDown() => StepProgrammatic(-1);

    /// <summary>Commits an open draft and moves one step (quietly: no strain, no announcement).</summary>
    private void StepProgrammatic(int toward)
    {
        CommitDraft();
        var next = Clamp(StepFrom(Value, toward));
        if (next != Value)
        {
            SetValueFrom(next, NumberFieldChangeSource.Programmatic);
        }
    }

    /// <summary>Sets the value for assistive technology: an open draft commits, and a value past a limit clamps to it.</summary>
    internal void SetValueFromAutomation(decimal value)
    {
        CommitDraft();
        CommitValue(value, NumberFieldChangeSource.Type);
    }

    /// <summary>Sets the value from the text assistive technology gives: it is read like a committed draft.</summary>
    internal void SetTextFromAutomation(string? text)
    {
        if (Parse(text) is { } parsed)
        {
            SetValueFromAutomation(Snap(parsed));
        }
    }

    // ---- Template -------------------------------------------------------------------------------------------------

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachParts();
        base.OnApplyTemplate(e);
        var scope = e.NameScope;
        _head = scope.Find<Control>(HeadPart);
        _note = scope.Find<NumberFieldLimitNote>(LimitNotePart);
        _decrease = scope.Find<FieldIconButton>(DecreaseButtonPart);
        _increase = scope.Find<FieldIconButton>(IncreaseButtonPart);
        _decreaseGlyph = scope.Find<NumberFieldStepGlyph>("PART_DecreaseGlyph");
        _increaseGlyph = scope.Find<NumberFieldStepGlyph>("PART_IncreaseGlyph");
        _group = scope.Find<NumberFieldValueGroup>(ValueGroupPart);
        _digits = scope.Find<RollingDigits>(DigitsPart);
        _editor = scope.Find<TextPresenter>("PART_TextPresenter");
        _live = scope.Find<SpecialInputsLiveRegion>(LiveRegionPart);

        foreach (var button in Steppers())
        {
            button.Click += OnStepperClick;
            button.PointerExited += OnStepperExited;
            button.PropertyChanged += OnStepperPropertyChanged;
            button.AddHandler(PointerMovedEvent, OnStepperMoved, RoutingStrategies.Bubble, true);
            button.AddHandler(PointerReleasedEvent, OnStepperReleased, RoutingStrategies.Bubble, true);
            button.AddHandler(PointerCaptureLostEvent, OnStepperCaptureLost, RoutingStrategies.Bubble | RoutingStrategies.Direct, true);
        }
        _group?.IsEditing = _editing;
        UpdateSized();
        UpdateHead();
        UpdateDisplay();
        UpdateAutomation();
    }

    /// <summary>The steppers of the applied template, minus first.</summary>
    private IEnumerable<FieldIconButton> Steppers()
    {
        if (_decrease is not null)
        {
            yield return _decrease;
        }
        if (_increase is not null)
        {
            yield return _increase;
        }
    }

    /// <summary>Unhooks the steppers of the template that is being replaced.</summary>
    private void DetachParts()
    {
        foreach (var button in Steppers())
        {
            button.Click -= OnStepperClick;
            button.PointerExited -= OnStepperExited;
            button.PropertyChanged -= OnStepperPropertyChanged;
            button.RemoveHandler(PointerMovedEvent, OnStepperMoved);
            button.RemoveHandler(PointerReleasedEvent, OnStepperReleased);
            button.RemoveHandler(PointerCaptureLostEvent, OnStepperCaptureLost);
        }
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new NumberFieldAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopHold();
        _keysDown.Clear();
        _strainTimer?.Stop();
        _pushedTimer?.Stop();
        // Timed feedback ends with the timers: nothing is left stuck on when the field comes back.
        PseudoClasses.Set(StrainPseudoClass, false);
        PseudoClasses.Set(StrainMaxPseudoClass, false);
        PseudoClasses.Set(StrainMinPseudoClass, false);
        PseudoClasses.Set(LimitTintPseudoClass, false);
        _pushed = 0;
        ClearUnder();
        UpdateNote();
    }

    // ---- Property changes -----------------------------------------------------------------------------------------

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var property = change.Property;
        if (property == ValueProperty)
        {
            OnValueChanged(change.GetOldValue<decimal>(), change.GetNewValue<decimal>());
        }
        else if (property == TextProperty)
        {
            if (!_syncingText)
            {
                OnUserTextChanged();
            }
        }
        else if (property == MinimumProperty || property == MaximumProperty || property == StepProperty ||
                 property == CultureProperty || property == MinimumFractionDigitsProperty ||
                 property == MaximumFractionDigitsProperty || property == UseGroupingProperty)
        {
            if (!_editing)
            {
                SyncText();
            }
            UpdateDisplay();
        }
        else if (property == IsLimitHintEnabledProperty || property == LimitHintFormatterProperty)
        {
            UpdateDisplay();
        }
        else if (property == IsEffectivelyEnabledProperty || property == IsReadOnlyProperty)
        {
            UpdateDisplay();
        }
        else if (property == IncreaseTextProperty || property == DecreaseTextProperty)
        {
            UpdateAutomation();
        }
        else if (property == WidthProperty)
        {
            UpdateSized();
        }
        else if (property == AutomationProperties.HelpTextProperty && !_writingHelpText && !_warnNoteApplied)
        {
            // The app's own help text, which the warn note is joined to and which is given back after it.
            _helpText = change.GetNewValue<string?>();
        }
    }

    /// <summary>The value changed: the display follows, a closed draft's text is rewritten, and the event says where it came from.</summary>
    private void OnValueChanged(decimal oldValue, decimal newValue)
    {
        var source = _pendingSource ?? NumberFieldChangeSource.Programmatic;
        if (!_editing)
        {
            SyncText();
        }
        UpdateDisplay();
        RaiseEvent(new NumberFieldValueChangedEventArgs(ValueChangedEvent, oldValue, newValue, source));
    }

    /// <summary>Sets the value from the field itself (a press, a key, a draft), so the event names <paramref name="source"/>.</summary>
    private void SetValueFrom(decimal value, NumberFieldChangeSource source)
    {
        var previous = _pendingSource;
        _pendingSource = source;
        try
        {
            SetCurrentValue(ValueProperty, value);
        }
        finally
        {
            _pendingSource = previous;
        }
    }

    /// <summary>Writes the formatted value into the editor (no draft).</summary>
    private void SyncText()
    {
        var text = FormatValue(Value);
        if (string.Equals(Text, text, StringComparison.Ordinal))
        {
            return;
        }
        _syncingText = true;
        try
        {
            SetCurrentValue(TextProperty, text);
        }
        finally
        {
            _syncingText = false;
        }
        if (IsFocused)
        {
            CollapseCaretToEnd();
        }
    }

    /// <summary>Puts the caret after the last character.</summary>
    private void CollapseCaretToEnd()
    {
        var end = Text?.Length ?? 0;
        SetCurrentValue(SelectionStartProperty, end);
        SetCurrentValue(SelectionEndProperty, end);
        SetCurrentValue(CaretIndexProperty, end);
    }

    // ---- Commit, strain, announce -------------------------------------------------------------------------------

    /// <summary>Every change from the field lands here (Arc <c>commitValue</c>): clamp, strain and announce at a limit.</summary>
    private bool CommitValue(decimal next, NumberFieldChangeSource source)
    {
        var clamped = Clamp(next);
        var limit = next > clamped ? 1 : next < clamped ? -1 : 0;
        if (limit != 0)
        {
            Strain(limit, source);
            Announce($"{FormatValue(clamped)}, {(limit > 0 ? "maximum" : "minimum")}");
        }
        else if (source == NumberFieldChangeSource.Button && clamped != Value)
        {
            Announce(FormatValue(clamped));
        }
        if (clamped == Value)
        {
            return false;
        }
        SetValueFrom(clamped, source);
        return true;
    }

    /// <summary>Moves the value so many steps (negative to lower it); true when it moved.</summary>
    private bool Nudge(int toward, long steps, NumberFieldChangeSource source)
    {
        return CommitValue(StepFrom(Value, toward * steps), source);
    }

    /// <summary>Announces a message politely; the same message twice in a row is not repeated.</summary>
    private void Announce(string message)
    {
        if (_live is null || string.Equals(_live.Message, message, StringComparison.Ordinal))
        {
            return;
        }
        _live.Announce(message);
    }

    /// <summary>
    /// A press past a limit: the value kicks toward it and springs home (a little further for each push in a row,
    /// capped), the refused stepper shakes once, the shell holds the strain state for 420ms and the note names the
    /// limit. Reduced motion keeps only a brief limit tint on the number.
    /// </summary>
    private void Strain(int edge, NumberFieldChangeSource source)
    {
        var now = s_clock.ElapsedMilliseconds;
        var count = _effort.Edge == edge && now - _effort.At < PushWindow ? _effort.Count + 1 : 1;
        _effort = (edge, count, now);
        var full = MotionPolicy.GetEffectiveLevel(this) == MotionLevel.Full;
        PseudoClasses.Set(StrainPseudoClass, true);
        PseudoClasses.Set(StrainMaxPseudoClass, edge > 0);
        PseudoClasses.Set(StrainMinPseudoClass, edge < 0);
        // Without full motion nothing kicks: the number takes the limit color for as long as the strain lasts (the theme).
        PseudoClasses.Set(LimitTintPseudoClass, !full);
        Restart(ref _strainTimer, StrainMilliseconds, () =>
        {
            PseudoClasses.Set(StrainPseudoClass, false);
            PseudoClasses.Set(StrainMaxPseudoClass, false);
            PseudoClasses.Set(StrainMinPseudoClass, false);
            PseudoClasses.Set(LimitTintPseudoClass, false);
        });
        if (full)
        {
            _group?.Kick(-edge * BumpVelocity * (1 + Math.Min(count - 1, PushCap) * PushGain));
            if (source is NumberFieldChangeSource.Button or NumberFieldChangeSource.Key)
            {
                (edge > 0 ? _increaseGlyph : _decreaseGlyph)?.Shake();
            }
        }
        if (IsLimitHintEnabled)
        {
            _pushed = edge;
            Restart(ref _pushedTimer, LimitHintMilliseconds, () =>
            {
                _pushed = 0;
                UpdateNote();
            });
            UpdateNote();
        }
    }

    /// <summary>Starts <paramref name="timer"/> anew (creating it the first time) to run <paramref name="elapsed"/> once after <paramref name="milliseconds"/>.</summary>
    private static void Restart(ref DispatcherTimer? timer, int milliseconds, Action elapsed)
    {
        if (timer is null)
        {
            var created = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            created.Tick += (_, _) =>
            {
                created.Stop();
                (created.Tag as Action)?.Invoke();
            };
            timer = created;
        }
        timer.Stop();
        timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        timer.Tag = elapsed;
        timer.Start();
    }

    // ---- Draft ------------------------------------------------------------------------------------------------------

    /// <summary>Whether a draft may hold a decimal separator: when the field shows fraction digits.</summary>
    private bool AllowsDecimal => Decimals > 0 || MaxFraction > 0;

    /// <summary>Whether a draft may hold a minus sign: when the minimum is below zero.</summary>
    private bool AllowsMinus => Minimum < 0;

    /// <summary>Strips from <paramref name="text"/> what a draft cannot hold.</summary>
    private string FilterDraft(string text)
        => NumberFieldNumbers.Filter(text, GroupSeparator, DecimalSeparator, AllowsDecimal, AllowsMinus);

    /// <inheritdoc />
    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this))
        {
            // Typing while a stepper has focus must not edit the draft.
            return;
        }
        if (!e.Handled && e.Text is { Length: > 0 } text)
        {
            var filtered = FilterDraft(text);
            if (filtered.Length == 0)
            {
                e.Handled = true;
                return;
            }
            e.Text = filtered;
        }
        base.OnTextInput(e);
    }

    /// <summary>The text changed by something else than the field: typing, paste, drop, undo or IME.</summary>
    private void OnUserTextChanged()
    {
        var text = Text ?? string.Empty;
        if (!string.Equals(FilterDraft(text), text, StringComparison.Ordinal))
        {
            // Paste, drop or IME text with characters a number cannot hold: strip them once the edit settles.
            if (!_sanitizePending)
            {
                _sanitizePending = true;
                Dispatcher.UIThread.Post(Sanitize, DispatcherPriority.Input);
            }
            return;
        }
        OnDraft(text);
    }

    /// <summary>Strips what a number cannot hold from pasted, dropped or composed text, keeping the caret where it reads.</summary>
    private void Sanitize()
    {
        _sanitizePending = false;
        var text = Text ?? string.Empty;
        var filtered = FilterDraft(text);
        if (string.Equals(filtered, text, StringComparison.Ordinal))
        {
            return;
        }
        var caret = Math.Clamp(CaretIndex, 0, text.Length);
        var removedBefore = caret - FilterDraft(text[..caret]).Length;
        _syncingText = true;
        try
        {
            SetCurrentValue(TextProperty, filtered);
        }
        finally
        {
            _syncingText = false;
        }
        var position = Math.Clamp(caret - removedBefore, 0, filtered.Length);
        SetCurrentValue(SelectionStartProperty, position);
        SetCurrentValue(SelectionEndProperty, position);
        SetCurrentValue(CaretIndexProperty, position);
        OnDraft(filtered);
    }

    /// <summary>Arc <c>onChange</c>: the draft applies live while valid, in range and on the grid.</summary>
    private void OnDraft(string draft)
    {
        if (!_editing)
        {
            _editStart = Value;
        }
        _group?.CaptureShift();
        SetEditing(true);
        var parsed = Parse(draft);
        if (parsed is { } value && value >= Minimum && value <= Maximum && Snap(value) == value)
        {
            CommitValue(value, NumberFieldChangeSource.Type);
        }
        // Past the maximum warns at once; under the minimum waits, since "1" is often the start of "12".
        ClearUnder();
        if (parsed is { } under && under < Minimum)
        {
            Restart(ref _underTimer, UnderWarnMilliseconds, () =>
            {
                _underWarn = true;
                UpdateNote();
            });
        }
        UpdateDisplay();
    }

    /// <summary>Ends the wait before a value under the minimum warns.</summary>
    private void ClearUnder()
    {
        _underTimer?.Stop();
        _underWarn = false;
    }

    /// <summary>Opens or closes the draft: while it is open the editor's text is the number cell.</summary>
    private void SetEditing(bool editing)
    {
        if (_editing == editing)
        {
            return;
        }
        _editing = editing;
        PseudoClasses.Set(EditingPseudoClass, editing);
        _group?.IsEditing = editing;
    }

    /// <summary>Commits an open draft: snapped to the grid and clamped (with strain when clamped).</summary>
    private void CommitDraft()
    {
        if (!_editing)
        {
            return;
        }
        _group?.CaptureShift();
        var parsed = Parse(Text);
        SetEditing(false);
        ClearUnder();
        if (parsed is { } value)
        {
            CommitValue(Snap(value), NumberFieldChangeSource.Type);
        }
        SyncText();
        UpdateDisplay();
    }

    /// <summary>Reverts an open draft to the value before editing.</summary>
    private void RevertDraft()
    {
        _group?.CaptureShift();
        SetEditing(false);
        ClearUnder();
        CommitValue(_editStart, NumberFieldChangeSource.Type);
        SyncText();
        CollapseCaretToEnd();
        UpdateDisplay();
    }

    // ---- Hold to repeat ---------------------------------------------------------------------------------------------

    /// <summary>One step now; after 400ms repeats that speed up (150ms × 0.86ⁿ, down to 40ms); held into a limit it
    /// keeps pushing every 240ms (the first push after 360ms).</summary>
    private void StartHold(int toward, decimal amount, NumberFieldChangeSource source)
    {
        StopHold();
        CommitDraft();
        var ratio = Math.Round(amount / EffectiveStep, MidpointRounding.AwayFromZero);
        _holdSteps = (long)Math.Clamp(ratio, 1m, int.MaxValue);
        _holdToward = toward;
        _holdSource = source;
        _holdCount = 0;
        if (source == NumberFieldChangeSource.Button)
        {
            SetPressedSide(toward);
        }
        var moved = Nudge(toward, _holdSteps, source);
        ScheduleHold(moved ? HoldDelay : LimitPush + 120);
    }

    /// <summary>Starts the hold timer anew with <paramref name="milliseconds"/> before its next repeat.</summary>
    private void ScheduleHold(double milliseconds)
    {
        if (_holdTimer is null)
        {
            _holdTimer = new DispatcherTimer();
            _holdTimer.Tick += (_, _) => HoldTick();
        }
        _holdTimer.Stop();
        _holdTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _holdTimer.Start();
    }

    /// <summary>The next repeat of a hold: one more step, then sooner (down to 40ms) or, into a limit, every 240ms.</summary>
    private void HoldTick()
    {
        _holdTimer?.Stop();
        if (_holdToward == 0)
        {
            return;
        }
        var moved = Nudge(_holdToward, _holdSteps, _holdSource);
        ScheduleHold(moved ? Math.Max(HoldFastest, 150 * Math.Pow(0.86, ++_holdCount)) : LimitPush);
    }

    /// <summary>Ends a hold: nothing repeats, the stepper is no longer pressed.</summary>
    private void StopHold()
    {
        _holdTimer?.Stop();
        _holdToward = 0;
        _holdPointer = null;
        SetPressedSide(0);
    }

    /// <summary>Remembers which stepper is held (-1 the minus one, 1 the plus one) and shows it.</summary>
    private void SetPressedSide(int side)
    {
        _pressedSide = side;
        PseudoClasses.Set(DecreasePressedPseudoClass, side < 0);
        PseudoClasses.Set(IncreasePressedPseudoClass, side > 0);
        UpdateGlyphPress();
    }

    /// <summary>Sinks a stepper's glyph while its stepper is pressed and can still move the value.</summary>
    private void UpdateGlyphPress()
    {
        var shown = Shown;
        var enabled = IsEffectivelyEnabled;
        _decreaseGlyph?.IsPressedVisual = enabled && shown > Minimum && (_pressedSide < 0 || _decrease?.IsPressed == true);
        _increaseGlyph?.IsPressedVisual = enabled && shown < Maximum && (_pressedSide > 0 || _increase?.IsPressed == true);
    }

    // ---- Keyboard -----------------------------------------------------------------------------------------------------

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this))
        {
            // Keys pressed on a stepper belong to the stepper, not to the draft.
            return;
        }
        if (IsReadOnly || !IsEffectivelyEnabled)
        {
            base.OnKeyDown(e);
            return;
        }
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var step = EffectiveStep;
        var large = EffectiveLargeStep;
        (int Toward, decimal Amount)? move = e.Key switch
        {
            Key.Up => (1, shift ? large : step),
            Key.Down => (-1, shift ? large : step),
            Key.PageUp => (1, large),
            Key.PageDown => (-1, large),
            _ => null
        };
        if (move is { } m)
        {
            e.Handled = true;
            // Auto-repeat key downs are ignored: the hold timer repeats instead.
            if (_keysDown.Add(e.Key))
            {
                StartHold(m.Toward, m.Amount, NumberFieldChangeSource.Key);
            }
            return;
        }
        // Home and End reach the limits; while a draft is open they move the caret as in any text field.
        if (!_editing && (e.Key == Key.Home || (e.Key == Key.End && Maximum < NumberFieldNumbers.MaxSafeInteger)))
        {
            e.Handled = true;
            CommitValue(e.Key == Key.Home ? Minimum : Maximum, NumberFieldChangeSource.Key);
            return;
        }
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (_editing)
            {
                CommitDraft();
                CollapseCaretToEnd();
            }
            else
            {
                SelectAll();
            }
            return;
        }
        if (e.Key == Key.Escape && _editing)
        {
            e.Handled = true;
            RevertDraft();
            return;
        }
        base.OnKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this))
        {
            return;
        }
        if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown)
        {
            _keysDown.Remove(e.Key);
            StopHold();
        }
        base.OnKeyUp(e);
    }

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this))
        {
            // A stepper took focus: the editor shows no caret.
            return;
        }
        base.OnGotFocus(e);
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, this))
        {
            return;
        }
        base.OnLostFocus(e);
        _keysDown.Clear();
        StopHold();
        CommitDraft();
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        // Extension: one step per notch over the focused field; unfocused fields let the page scroll.
        if (!IsFocused || !IsEffectivelyEnabled || IsReadOnly || e.Delta.Y == 0)
        {
            base.OnPointerWheelChanged(e);
            return;
        }
        e.Handled = true;
        if (Math.Sign(e.Delta.Y) != Math.Sign(_wheel))
        {
            _wheel = 0;
        }
        _wheel += e.Delta.Y;
        while (Math.Abs(_wheel) >= 1)
        {
            var toward = Math.Sign(_wheel);
            _wheel -= toward;
            CommitDraft();
            Nudge(toward, 1, NumberFieldChangeSource.Wheel);
        }
    }

    // ---- Pointer ------------------------------------------------------------------------------------------------------

    /// <summary>Which part of the field the pointer of <paramref name="e"/> is over.</summary>
    private Region RegionOf(PointerEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null && !ReferenceEquals(visual, this); visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, _decrease))
            {
                return Region.Decrease;
            }
            if (ReferenceEquals(visual, _increase))
            {
                return Region.Increase;
            }
            if (ReferenceEquals(visual, Frame) || ReferenceEquals(visual, _group))
            {
                if (_editor is not null && _group is not null)
                {
                    var p = e.GetPosition(_editor);
                    var g = e.GetPosition(_group);
                    if (p.X >= 0 && p.X <= _editor.Bounds.Width && g.Y >= 0 && g.Y <= _group.Bounds.Height)
                    {
                        return Region.Editor;
                    }
                }
                return Region.Value;
            }
        }
        return Region.Other;
    }

    /// <summary>Before anything else sees a press: steppers step without taking focus, the value area focuses the editor, and the rest is swallowed.</summary>
    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        switch (RegionOf(e))
        {
            case Region.Decrease:
            case Region.Increase:
            {
                // Mouse presses keep focus where it was; an open draft commits with the step.
                e.Handled = true;
                var button = RegionOf(e) == Region.Increase ? _increase : _decrease;
                if (button is null || !IsEffectivelyEnabled || IsReadOnly)
                {
                    return;
                }
                if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                {
                    return;
                }
                // Capture first: the implicit capture it replaces must not read as the hold's capture loss.
                e.Pointer.Capture(button);
                StartHold(ReferenceEquals(button, _increase) ? 1 : -1, EffectiveStep, NumberFieldChangeSource.Button);
                _holdPointer = e.Pointer;
                break;
            }
            case Region.Value:
                // Arc: a click on the value area outside the editor focuses it and selects the number.
                e.Handled = true;
                if (IsEffectivelyEnabled)
                {
                    Focus(NavigationMethod.Pointer);
                    SelectAll();
                }
                break;
            case Region.Other:
                if (!ReferenceEquals(e.Source, this))
                {
                    e.Handled = true;
                }
                break;
        }
    }

    /// <summary>Before anything else sees a release: steppers do not take focus on a touch release either.</summary>
    private void OnPreviewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        // Touch focuses on release: keep steppers from taking focus there too.
        if (RegionOf(e) is Region.Decrease or Region.Increase)
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (RegionOf(e) != Region.Editor)
        {
            e.Handled = true;
            return;
        }
        base.OnPointerPressed(e);
    }

    /// <summary>The held stepper was released: the hold ends and the pointer is let go.</summary>
    private void OnStepperReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _holdPointer))
        {
            StopHold();
            if (sender is IInputElement element && ReferenceEquals(e.Pointer.Captured, element))
            {
                e.Pointer.Capture(null);
            }
        }
    }

    /// <summary>The pointer moved while a stepper is held: leaving the stepper ends the hold.</summary>
    private void OnStepperMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _holdPointer) || sender is not Control button)
        {
            return;
        }
        // Arc stops on pointerleave: leaving the stepper while held ends the hold.
        if (!new Rect(button.Bounds.Size).Contains(e.GetPosition(button)))
        {
            StopHold();
            e.Pointer.Capture(null);
        }
    }

    /// <summary>The pointer left a stepper that is held without a capture: the hold ends.</summary>
    private void OnStepperExited(object? sender, PointerEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _holdPointer) && e.Pointer.Captured is null)
        {
            StopHold();
        }
    }

    /// <summary>The held stepper lost its pointer capture: the hold ends.</summary>
    private void OnStepperCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _holdPointer))
        {
            StopHold();
        }
    }

    /// <summary>A stepper was activated by the keyboard or assistive technology: one step.</summary>
    private void OnStepperClick(object? sender, RoutedEventArgs e)
    {
        // Keyboard and assistive activations take one step.
        if (IsReadOnly || !IsEffectivelyEnabled)
        {
            return;
        }
        CommitDraft();
        Nudge(ReferenceEquals(sender, _increase) ? 1 : -1, 1, NumberFieldChangeSource.Button);
    }

    /// <summary>A stepper's press state changed: its glyph sinks or comes back.</summary>
    private void OnStepperPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Avalonia.Controls.Button.IsPressedProperty)
        {
            UpdateGlyphPress();
        }
    }

    // ---- Display --------------------------------------------------------------------------------------------------------

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var cap = double.IsNaN(Width) && double.IsFinite(availableSize.Width)
            ? availableSize.Width
            : double.PositiveInfinity;
        if (Frame is not null)
        {
            Frame.MaxWidth = cap;
        }
        if (_head is not null)
        {
            _head.MaxWidth = cap;
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>An explicit width stretches the shell and the head; the theme selects on the pseudo-class.</summary>
    private void UpdateSized() => PseudoClasses.Set(SizedPseudoClass, !double.IsNaN(Width));

    /// <summary>The head row is on screen only while it has something to say (Arc also shows it for a label).</summary>
    private void UpdateHead()
    {
        _head?.IsVisible = _note?.IsShown ?? false;
    }

    /// <summary>Writes the shown value to the digits and the steppers' states.</summary>
    private void UpdateDisplay()
    {
        var shown = Shown;
        if (_digits is not null)
        {
            _digits.CultureName = EffectiveCulture.Name;
            _digits.UseGrouping = UseGrouping;
            _digits.Decimals = NumberFieldNumbers.FractionDigitsIn(FormatValue(shown), DecimalSeparator);
            _digits.Value = (double)NumberFieldNumbers.Round(shown, MaxFraction);
        }
        PseudoClasses.Set(AtMaxPseudoClass, shown >= Maximum);
        PseudoClasses.Set(AtMinPseudoClass, shown <= Minimum);
        UpdateGlyphPress();
        UpdateNote();
    }

    /// <summary>The note's text for the limit at <paramref name="edge"/> (1 a maximum, -1 a minimum, 0 none).</summary>
    private string? NoteText(int edge)
    {
        if (edge == 0)
        {
            return null;
        }
        var limit = edge > 0 ? Maximum : Minimum;
        if (LimitHintFormatter is { } formatter)
        {
            return formatter(edge > 0 ? NumberFieldLimitEdge.Maximum : NumberFieldLimitEdge.Minimum, limit);
        }
        return $"{(edge > 0 ? "Max" : "Min")} {FormatValue(limit)}";
    }

    /// <summary>Shows or hides the note: a typed value past a limit names it, else the last push does for 1.5s.</summary>
    private void UpdateNote()
    {
        var outside = Outside();
        PseudoClasses.Set(WarnPseudoClass, outside != 0);
        var edge = IsLimitHintEnabled ? (outside != 0 ? outside : _pushed) : 0;
        if (_note is not null)
        {
            if (NoteText(edge) is { } text)
            {
                _note.Show(text, edge);
            }
            else
            {
                _note.Hide();
            }
        }
        UpdateHead();
        UpdateAutomation();
    }

    /// <summary>Names the steppers for assistive technology, and joins a typed value past a limit to the help text.</summary>
    private void UpdateAutomation()
    {
        if (_decrease is not null)
        {
            AutomationProperties.SetName(_decrease, DecreaseText);
        }
        if (_increase is not null)
        {
            AutomationProperties.SetName(_increase, IncreaseText);
        }
        var note = IsLimitHintEnabled ? NoteText(Outside()) : null;
        var apply = note is { Length: > 0 };
        var text = apply ? (string.IsNullOrEmpty(_helpText) ? note : $"{_helpText} {note}") : _helpText;
        if (apply != _warnNoteApplied || text != AutomationProperties.GetHelpText(this))
        {
            _writingHelpText = true;
            try
            {
                AutomationProperties.SetHelpText(this, text);
            }
            finally
            {
                _writingHelpText = false;
            }
        }
        _warnNoteApplied = apply;
    }
}

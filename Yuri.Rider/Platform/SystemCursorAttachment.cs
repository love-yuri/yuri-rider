using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Yuri.Rider.Platform;

/// <summary>
/// Shows the system cursor theme on one window or popup root. The root carries the theme's arrow, which every element
/// without a cursor of its own inherits. For an element that sets a standard cursor itself (a text field's beam, the
/// code editor's beam and hand, which it sets on every mouse move), the theme's shape of the same kind stands in the
/// moment the element asks for it — inside the change itself, before any shape reaches the screen — and it sticks
/// until the app asks for another kind. The standard shape and the theme's never take turns: when they did, the
/// pointer flickered between the two styles on every mouse move.
/// </summary>
internal sealed class SystemCursorAttachment {
    /// <summary>
    /// Defines the <see cref="GetEnabled" /> property. A style sets it on the content presenters and on the popup
    /// hosts shown as overlays (see <see cref="SystemCursorTheme.Install" />): it is how a root says it wants the
    /// theme, and the first one attaches the swap below for the whole app.
    /// </summary>
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SystemCursorAttachment, Control, bool>("Enabled");

    /// <summary>The theme to render the shapes with, of the first root that asked for one.</summary>
    private static SystemCursors? s_cursors;

    /// <summary>Whether the swap of standard cursors for the theme's is hooked up.</summary>
    private static bool s_hooked;

    /// <summary>The standard shapes of every element whose cursor was swapped.</summary>
    private static readonly ConditionalWeakTable<InputElement, CursorRole> s_roles = new();

    /// <summary>The elements whose writes have not settled yet (see <see cref="AdoptAll" />).</summary>
    private static readonly List<(InputElement Element, CursorRole Role)> s_pending = [];

    static SystemCursorAttachment()
    {
        EnabledProperty.Changed.AddClassHandler<Control>(OnEnabledChanged);
    }

    /// <summary>Whether the root <paramref name="control" /> is in shows the system cursor theme.</summary>
    public static bool GetEnabled(Control control)
    {
        return control.GetValue(EnabledProperty);
    }

    /// <summary>Shows the system cursor theme in the root <paramref name="control" /> is in: a window, or the root of a popup.</summary>
    public static void SetEnabled(Control control, bool value)
    {
        control.SetValue(EnabledProperty, value);
    }

    /// <summary>Shows the theme on the root the control just joined.</summary>
    private static void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is Control control) {
            control.AttachedToVisualTree -= OnAttachedToVisualTree;
            if (TopLevel.GetTopLevel(control) is { } root) {
                ShowTheme(control, root);
            }
        }
    }

    /// <summary>Shows the theme on the root <paramref name="control" /> is in, now or once it reaches it.</summary>
    private static void OnEnabledChanged(Control control, AvaloniaPropertyChangedEventArgs change)
    {
        if (!change.GetNewValue<bool>()) {
            return;
        }

        // A presenter is styled as it joins the tree: the root it is in may not be reachable from it yet.
        if (TopLevel.GetTopLevel(control) is { } root) {
            ShowTheme(control, root);
        } else {
            control.AttachedToVisualTree += OnAttachedToVisualTree;
        }
    }

    /// <summary>Shows the theme on <paramref name="root" />, and hooks up the swap for the whole app.</summary>
    private static void ShowTheme(Control control, TopLevel root)
    {
        SystemCursors.Current?.Attach(root);
    }

    /// <summary>Watches the cursors of the app and draws the root's arrow with the theme's.</summary>
    /// <param name="topLevel">The window or popup root.</param>
    /// <param name="cursors">The theme's cursors.</param>
    public SystemCursorAttachment(TopLevel topLevel, SystemCursors cursors)
    {
        s_cursors = cursors;
        if (!s_hooked) {
            s_hooked = true;
            InputElement.CursorProperty.Changed.AddClassHandler<InputElement>(OnCursorChanged);
        }

        if (cursors.TryGet(null, out Cursor? arrow)) {
            topLevel.Cursor = arrow;
        }
    }

    /// <summary>
    /// Swaps the standard cursor an element was just given for the theme's shape of the same kind, inside the change
    /// itself: the shape that reaches the screen is the theme's from the first moment. The shape then sticks through
    /// the rest of the writes around it — the code editor writes its beam and then its hand within one mouse move —
    /// and the kind they settle on shows at the end of the moment (see <see cref="AdoptAll" />).
    /// </summary>
    private static void OnCursorChanged(InputElement element, AvaloniaPropertyChangedEventArgs change)
    {
        if (s_cursors is not { } cursors || change.NewValue is not Cursor cursor ||
            !SystemCursors.TryKindOf(cursor, out StandardCursorType kind) || kind == StandardCursorType.None) {
            // The theme's own bitmap, a hidden pointer, or a cleared cursor: what shows stands until the writes settle.
            return;
        }

        CursorRole role = s_roles.GetOrCreateValue(element);
        role.Asked = kind;
        QueueAdopt(element, role);
        Cursor shown = cursors.Themed(role.Shown ?? kind) ?? cursor;
        if (!ReferenceEquals(element.Cursor, shown)) {
            element.Cursor = shown;
        }
    }

    /// <summary>Queues one element's writes to settle; the writes of the moment settle together.</summary>
    private static void QueueAdopt(InputElement element, CursorRole role)
    {
        foreach ((InputElement queued, _) in s_pending) {
            if (ReferenceEquals(queued, element)) {
                return;
            }
        }

        if (s_pending.Count == 0) {
            // After the current moment of input, not inside it: the writes around one mouse move settle as one.
            Dispatcher.UIThread.Post(AdoptAll, DispatcherPriority.Background);
        }

        s_pending.Add((element, role));
    }

    /// <summary>Shows the kind the app last asked for on every element whose writes settled.</summary>
    private static void AdoptAll()
    {
        foreach ((InputElement element, CursorRole role) in s_pending) {
            if (s_cursors is { } cursors && role.Asked is { } asked && asked != role.Shown) {
                role.Shown = asked;
                if (cursors.Themed(asked) is { } shown) {
                    element.Cursor = shown;
                }
            }
        }

        s_pending.Clear();
    }

    /// <summary>The standard shapes one element's cursor has taken.</summary>
    private sealed class CursorRole {
        /// <summary>The kind the theme's shape on the element is of; null before the first one.</summary>
        public StandardCursorType? Shown { get; set; }

        /// <summary>The kind the app last asked for, which shows once the writes around it settle.</summary>
        public StandardCursorType? Asked { get; set; }
    }
}

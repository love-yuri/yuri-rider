using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Yuri.Rider.Platform;

/// <summary>
/// The shapes of the system cursor theme as cursors of the app, ready to stand in for the standard cursor of the same
/// kind (arrow, text beam, the resize arrows...). The cursors live as long as the app.
/// </summary>
internal sealed class SystemCursors {
    /// <summary>The size Hyprland uses when <c>HYPRCURSOR_SIZE</c> is not set.</summary>
    private const int DefaultSize = 24;

    /// <summary>
    /// The theme's names of every standard cursor, in the order of <see cref="StandardCursorType" />: the XCursor name
    /// first, then its other spellings. The theme, or hyprcursor's aliases, provide one of them.
    /// </summary>
    private static readonly string[][] Shapes = [
        ["left_ptr", "default", "arrow"],
        ["xterm", "text", "ibeam"],
        ["watch", "wait"],
        ["crosshair", "cross", "tcross"],
        ["up_arrow", "sb_up_arrow", "up-arrow"],
        ["ew-resize", "sb_h_double_arrow", "col-resize", "size-hor"],
        ["ns-resize", "sb_v_double_arrow", "row-resize", "size-ver"],
        ["fleur", "all-scroll", "move"],
        ["not-allowed", "crossed_circle", "forbidden"],
        ["pointer", "hand2", "pointing_hand"],
        ["progress", "left_ptr_watch"],
        ["help", "question_arrow"],
        ["top_side", "n-resize"],
        ["bottom_side", "s-resize"],
        ["left_side", "w-resize"],
        ["right_side", "e-resize"],
        ["top_left_corner", "nw-resize"],
        ["top_right_corner", "ne-resize"],
        ["bottom_left_corner", "sw-resize"],
        ["bottom_right_corner", "se-resize"],
        ["grabbing", "dnd-move", "closedhand"],
        ["dnd-copy", "copy"],
        ["dnd-link", "alias"]
    ];

    /// <summary>hyprcursor and cairo, already loaded.</summary>
    private readonly HyprCursorLibrary _library;

    /// <summary>The loaded theme; hyprcursor resolves the shape names of <see cref="Shapes" /> through it.</summary>
    private readonly nint _manager;

    /// <summary>
    /// The size every shape is rendered at, in device pixels: the theme's size times the scaling of the interface.
    /// Known once the main window exists, so it is read with the first shape.
    /// </summary>
    private uint? _pixelSize;

    /// <summary>The cursors made so far, by type; null where the theme could not render the shape.</summary>
    private readonly Dictionary<StandardCursorType, Cursor?> _cursors = [];

    /// <summary>The windows and popup roots showing the theme, each with its own attachment.</summary>
    private readonly ConditionalWeakTable<TopLevel, SystemCursorAttachment> _attachments = new();

    /// <summary>The theme of this run; null until <see cref="TryCreate()" /> made one.</summary>
    public static SystemCursors? Current { get; private set; }

    private SystemCursors(HyprCursorLibrary library, nint manager)
    {
        _library = library;
        _manager = manager;
    }

    /// <summary>
    /// Loads the theme Hyprland draws with: the one <c>HYPRCURSOR_THEME</c> names, else the one hyprcursor picks as it
    /// does for Hyprland. Null when hyprcursor is not installed or the theme does not load.
    /// </summary>
    public static SystemCursors? TryCreate()
    {
        var library = new HyprCursorLibrary();
        if (library.IsLoaded) {
            string? theme = Environment.GetEnvironmentVariable("HYPRCURSOR_THEME") is { Length: > 0 } named ? named : null;
            nint manager = library.CreateManager(theme);
            if (manager != 0) {
                return Current = new SystemCursors(library, manager);
            }
        }

        library.Dispose();
        return null;
    }

    /// <summary>
    /// The theme's shape for <paramref name="standard" /> when it is a standard cursor (arrow, text beam, ...; null is
    /// the default arrow). False for a bitmap cursor of the app, which stays as it is, and for a hidden pointer.
    /// </summary>
    public bool TryGet(Cursor? standard, out Cursor? themed)
    {
        if (!TryKindOf(standard, out StandardCursorType type)) {
            themed = null;
            return false;
        }

        themed = type == StandardCursorType.None ? null : Get(type);
        return themed is not null;
    }

    /// <summary>The theme's shape of a standard kind, or null when the theme cannot render it.</summary>
    /// <param name="type">The standard kind (arrow, text beam, ...).</param>
    internal Cursor? Themed(StandardCursorType type)
    {
        return Get(type);
    }

    /// <summary>
    /// The standard kind a cursor stands for (arrow, text beam, ...; null is the default arrow). False for a bitmap
    /// cursor of the app and for a hidden pointer, which have no standard kind.
    /// </summary>
    /// <param name="standard">The cursor to read.</param>
    /// <param name="type">The kind it stands for.</param>
    public static bool TryKindOf(Cursor? standard, out StandardCursorType type)
    {
        // A standard cursor is named after its StandardCursorType member ("Ibeam"); a bitmap cursor is not one of them.
        type = StandardCursorType.Arrow;
        return standard is null || Enum.TryParse(standard.ToString(), out type);
    }

    /// <summary>Shows the theme on <paramref name="topLevel" />: a window, or the root of a popup.</summary>
    /// <param name="topLevel">The window or popup root.</param>
    public void Attach(TopLevel topLevel)
    {
        if (!_attachments.TryGetValue(topLevel, out SystemCursorAttachment? attachment)) {
            attachment = new SystemCursorAttachment(topLevel, this);
            _attachments.Add(topLevel, attachment);
        }
    }

    /// <summary>The theme's shape of a standard type, or null when the theme cannot render it.</summary>
    private Cursor? Get(StandardCursorType type)
    {
        if (!_cursors.TryGetValue(type, out Cursor? cursor)) {
            cursor = TryCreate(type);
            _cursors[type] = cursor;
        }

        return cursor;
    }

    /// <summary>
    /// The size to render every shape at, in device pixels: the theme's size (<c>HYPRCURSOR_SIZE</c>, Hyprland's
    /// default otherwise) times the scaling of the main window, so the cursor grows with the interface as it does with
    /// a monitor's scale.
    /// </summary>
    private uint GetPixelSize()
    {
        int size = int.TryParse(Environment.GetEnvironmentVariable("HYPRCURSOR_SIZE"), out int configured) && configured > 0
            ? configured
            : DefaultSize;
        Window? window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        return (uint)Math.Max(1, (int)Math.Round(size * (window?.RenderScaling ?? 1.0)));
    }

    /// <summary>Renders the type's shape into a cursor; null when the theme has none of its names.</summary>
    private Cursor? TryCreate(StandardCursorType type)
    {
        int index = (int)type;
        if ((uint)index >= (uint)Shapes.Length) {
            return null;
        }

        foreach (string shape in Shapes[index]) {
            if (_library.TryRender(_manager, shape, _pixelSize ??= GetPixelSize(), out byte[] pixels, out int stride,
                    out PixelSize size, out PixelPoint hotSpot)) {
                unsafe {
                    fixed (byte* pointer = pixels) {
                        // At 96 dpi a bitmap's logical size is its pixel size, so no platform rescales it.
                        using var bitmap = new Bitmap(PixelFormats.Bgra8888, AlphaFormat.Premul, (nint)pointer, size,
                            new Vector(96, 96), stride);
                        return new Cursor(bitmap, hotSpot);
                    }
                }
            }
        }

        return null;
    }
}

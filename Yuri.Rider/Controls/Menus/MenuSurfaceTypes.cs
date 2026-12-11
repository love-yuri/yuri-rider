// Ported from TKCode.Arc (src/TKCode.Arc/Menus/_Shared/MenuSurfaceTypes.cs), MIT license. Differences from upstream: only
// the dropdown family is here (no context menu, account panel or bottom sheet), so MenuSurfaceVariant has one member.

using Avalonia.Interactivity;

namespace Yuri.Rider.Controls;

/// <summary>Geometry and motion family of a <see cref="MenuSurface" />.</summary>
public enum MenuSurfaceVariant
{
    /// <summary>
    /// Dropdown menu: 36 px rows, 26 px panel radius, 12 rem minimum width. Enters from the trigger edge (5 px, 0.97
    /// scale) on Arc's 580 ms CSS spring with a 160 ms fade; closes in 130 ms.
    /// </summary>
    Dropdown
}

/// <summary>Side of the anchor the menu opens on (flips automatically when there is no room).</summary>
public enum MenuSide
{
    /// <summary>Under the anchor.</summary>
    Bottom,

    /// <summary>Over the anchor.</summary>
    Top,

    /// <summary>Left of the anchor.</summary>
    Left,

    /// <summary>Right of the anchor.</summary>
    Right
}

/// <summary>Alignment of the menu against the anchor edge it opens from.</summary>
public enum MenuAlignment
{
    /// <summary>The menu's start lines up with the anchor's start.</summary>
    Start,

    /// <summary>The menu is centered on the anchor.</summary>
    Center,

    /// <summary>The menu's end lines up with the anchor's end (the default).</summary>
    End
}

/// <summary>How a <see cref="MenuEntry" /> toggles when it is activated.</summary>
public enum MenuEntryToggleType
{
    /// <summary>A command row.</summary>
    None,

    /// <summary>Flips <see cref="MenuEntry.IsChecked" /> and shows a check.</summary>
    CheckBox,

    /// <summary>Checks the entry and unchecks the other entries of its <see cref="MenuEntry.GroupName" />; shows a dot.</summary>
    Radio
}

/// <summary>Where the keyboard position starts when a menu opens.</summary>
public enum MenuOpenFocus
{
    /// <summary>The surface takes focus without a highlight (a pointer opening).</summary>
    Surface,

    /// <summary>The first enabled row is highlighted (Enter, Space or ArrowDown on the trigger).</summary>
    First,

    /// <summary>The last enabled row is highlighted (ArrowUp on the trigger).</summary>
    Last,

    /// <summary>Focus stays where it is (a menu that starts open never steals focus).</summary>
    None
}

/// <summary>Arguments of <see cref="MenuSurface.ItemClicked" /> and the owners' <c>ItemClicked</c> events.</summary>
public class MenuEntryClickedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments.</summary>
    /// <param name="routedEvent">The event being raised.</param>
    /// <param name="entry">The activated row.</param>
    /// <param name="item">The data item behind the row.</param>
    public MenuEntryClickedEventArgs(RoutedEvent routedEvent, MenuEntry entry, object? item)
        : base(routedEvent)
    {
        Entry = entry;
        Item = item;
    }

    /// <summary>The activated row.</summary>
    public MenuEntry Entry { get; }

    /// <summary>The data item behind the row (the entry itself for entries declared inline).</summary>
    public object? Item { get; }

    /// <summary>The entry's <see cref="MenuEntry.Header" />.</summary>
    public object? Header => Entry.Header;
}

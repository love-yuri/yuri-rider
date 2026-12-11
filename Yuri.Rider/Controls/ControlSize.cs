// Ported from TKCode.Arc (src/TKCode.Arc.Core/Primitives: ControlSize.cs and FieldVariant.cs), MIT license.

namespace Yuri.Rider.Controls;

/// <summary>
/// The height of a control: Arc's three sizes. Small is 36 px, Medium 44 (the default of most controls) and Large 50.
/// </summary>
public enum ControlSize
{
    /// <summary>36 px: tables, toolbars and inline actions.</summary>
    Small,

    /// <summary>44 px: forms, dialogs and settings.</summary>
    Medium,

    /// <summary>50 px: a single prominent action.</summary>
    Large
}

/// <summary>The chrome of a field's trigger (the select, the dropdown menu's built-in trigger).</summary>
public enum FieldVariant
{
    /// <summary>A bordered box (the default).</summary>
    Outline,

    /// <summary>No border or fill at rest; a muted fill on hover, press and while open.</summary>
    Ghost
}

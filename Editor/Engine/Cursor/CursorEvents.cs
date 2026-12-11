// Ported from vscode (src/vs/editor/common/cursorEvents.ts, commit b57d5c9e), MIT license.
// The two event interfaces are records.

namespace Yuri.Rider.Editor.Engine.Cursor;

/// <summary>Why the cursor changed its position.</summary>
internal enum CursorChangeReason
{
    /// <summary>Unknown or not set.</summary>
    NotSet = 0,

    /// <summary>The model's whole value was replaced (<c>SetValue</c>).</summary>
    ContentFlush = 1,

    /// <summary>The model changed outside this cursor and the cursor recovers its position from its markers.</summary>
    RecoverFromMarkers = 2,

    /// <summary>An explicit user gesture.</summary>
    Explicit = 3,

    /// <summary>A paste.</summary>
    Paste = 4,

    /// <summary>An undo.</summary>
    Undo = 5,

    /// <summary>A redo.</summary>
    Redo = 6,
}

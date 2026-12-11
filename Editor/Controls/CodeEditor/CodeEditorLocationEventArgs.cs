using Yuri.Rider.Editor.Engine;

namespace Yuri.Rider.Editor;

/// <summary>
/// Where a <see cref="CodeEditor"/> is asked to show something in another document: the arguments of
/// <see cref="CodeEditor.OpenLocationRequested"/>.
/// </summary>
public sealed class CodeEditorLocationEventArgs : EventArgs
{
    /// <summary>Creates the arguments of a location.</summary>
    /// <param name="uri">The document.</param>
    /// <param name="range">The range in it to show (what a definition selects).</param>
    public CodeEditorLocationEventArgs(Uri uri, TextRange range)
    {
        Uri = uri;
        Range = range;
    }

    /// <summary>The document the location is in.</summary>
    public Uri Uri { get; }

    /// <summary>The range in it to select and reveal.</summary>
    public TextRange Range { get; }
}

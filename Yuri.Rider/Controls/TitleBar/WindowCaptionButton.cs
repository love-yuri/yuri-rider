using Avalonia.Controls;
using AvaloniaButton = Avalonia.Controls.Button;

namespace Yuri.Rider.Controls;

/// <summary>
/// Minimize, maximize / restore or close in a <see cref="WindowCaptionButtons"/>: a square, unfocusable ghost button with
/// a glyph. It is its own type so the caption buttons' theme owns its look (close turns danger under the pointer) without
/// restyling other buttons.
/// </summary>
internal sealed class WindowCaptionButton : AvaloniaButton
{
}

// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/Tabs/TabCloseRequestedEventArgs.cs), MIT license.
// Differences from upstream: the container is a DocumentTab.

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Yuri.Rider.Controls;

/// <summary>
/// Arguments of <see cref="DocumentTabs.TabCloseRequested"/>: the user asked to close a tab (its close button, a middle
/// click or Delete on the focused tab). The tabs never remove the tab themselves: remove <see cref="Item"/> from the
/// items source to close it, or leave it to keep it open (for example while asking to save).
/// </summary>
public sealed class DocumentTabCloseRequestedEventArgs : RoutedEventArgs
{
    /// <summary>Creates the arguments for <paramref name="routedEvent"/>.</summary>
    /// <param name="routedEvent">The event that is raised.</param>
    /// <param name="item">The data item of the tab, or the tab itself.</param>
    /// <param name="index">The index of the tab in the list.</param>
    /// <param name="container">The tab's container.</param>
    public DocumentTabCloseRequestedEventArgs(RoutedEvent routedEvent, object? item, int index, DocumentTab container)
        : base(routedEvent)
    {
        Item = item;
        Index = index;
        Container = container;
    }

    /// <summary>The item to remove: the data item of a generated tab, or the <see cref="DocumentTab"/> itself.</summary>
    public object? Item { get; }

    /// <summary>The index of the tab in the list when the request was made.</summary>
    public int Index { get; }

    /// <summary>The tab's container.</summary>
    public DocumentTab Container { get; }
}

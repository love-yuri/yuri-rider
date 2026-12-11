// Vendored from TKCode.Arc 1.3.2 (https://github.com/AIDotNet/TKCode.Arc, MIT), Tables/TreeView/TreeViewItem.cs.
// Unchanged from upstream, except that it notifies the vendored TreeView of this namespace.
using Avalonia;
using Avalonia.Collections;
using Avalonia.Data;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Metadata;

namespace Yuri.Rider.Controls;

/// <summary>
/// A node written inline in a <see cref="TreeView"/> (Arc's <c>TreeNode</c>): a label, optional icon and child
/// nodes. A node with children is a folder. Not a control: the tree draws its rows itself (virtualized), so
/// nodes stay cheap however many there are.
/// <code>
/// &lt;controls:TreeView&gt;
///   &lt;controls:TreeViewItem Header="src" IsExpanded="True"&gt;
///     &lt;controls:TreeViewItem Header="app.tsx" /&gt;
///   &lt;/controls:TreeViewItem&gt;
/// &lt;/controls:TreeView&gt;
/// </code>
/// </summary>
public class TreeViewItem : StyledElement
{
    /// <summary>The label of the node's row.</summary>
    public static readonly StyledProperty<string?> HeaderProperty =
        AvaloniaProperty.Register<TreeViewItem, string?>(nameof(Header));

    /// <summary>Optional 24x24 stroked glyph (for example an <see cref="Icons"/> member) replacing the folder / file icon.</summary>
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<TreeViewItem, Geometry?>(nameof(Icon));

    /// <summary>Whether the folder is open (two-way; the tree keeps it in sync).</summary>
    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<TreeViewItem, bool>(nameof(IsExpanded), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// A disabled node is shown dimmed and cannot be selected or invoked. Keyboard focus can still reach it, so a
    /// disabled folder still opens and its children stay reachable.
    /// </summary>
    public static readonly StyledProperty<bool> IsDisabledProperty =
        AvaloniaProperty.Register<TreeViewItem, bool>(nameof(IsDisabled));

    private readonly AvaloniaList<TreeViewItem> _items = new();

    /// <summary>Creates the node; its <see cref="Items"/> join the logical tree as they come and go.</summary>
    public TreeViewItem()
    {
        _items.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is not null)
            {
                foreach (TreeViewItem item in e.OldItems)
                {
                    LogicalChildren.Remove(item);
                }
            }
            if (e.NewItems is not null)
            {
                foreach (TreeViewItem item in e.NewItems)
                {
                    LogicalChildren.Add(item);
                }
            }
            NotifyOwner(structure: true);
        };
    }

    /// <summary>Label of the row.</summary>
    public string? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary><inheritdoc cref="IconProperty"/></summary>
    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Whether the folder is open (two-way; the tree keeps it in sync).</summary>
    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <inheritdoc cref="IsDisabledProperty"/>
    public bool IsDisabled
    {
        get => GetValue(IsDisabledProperty);
        set => SetValue(IsDisabledProperty, value);
    }

    /// <summary>Child nodes.</summary>
    [Content]
    public AvaloniaList<TreeViewItem> Items => _items;

    /// <summary>Any value the application wants to carry (for example a path or id).</summary>
    public object? Value { get; set; }

    /// <summary>The label; an empty string without one.</summary>
    public override string ToString() => Header ?? string.Empty;

    /// <summary>Tells the owning <see cref="TreeView"/> when the label, the icon or the expansion of the node changed.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty)
        {
            NotifyOwner(structure: true, expansion: true);
        }
        else if (change.Property == HeaderProperty || change.Property == IconProperty || change.Property == IsDisabledProperty)
        {
            NotifyOwner(structure: false);
        }
    }

    private void NotifyOwner(bool structure, bool expansion = false)
    {
        ILogical? current = this;
        while (current is not null)
        {
            if (current is TreeView tree)
            {
                tree.OnInlineItemChanged(this, structure, expansion);
                return;
            }
            current = current.LogicalParent;
        }
    }
}

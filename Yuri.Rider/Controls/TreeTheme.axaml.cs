using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Yuri.Rider.Controls;

/// <summary>
/// The dictionary of <c>Controls/TreeTheme.axaml</c>: the control theme of the vendored Explorer tree.
/// App.cs puts it in the application resources, where the tree finds it by its type key. The XAML is compiled
/// at build time; this loads it (Avalonia's name generator skips resource dictionaries, so the loading is here).
/// </summary>
public partial class TreeTheme : ResourceDictionary {
    /// <summary>Builds the dictionary from its XAML.</summary>
    public TreeTheme()
    {
        AvaloniaXamlLoader.Load(this);
    }
}

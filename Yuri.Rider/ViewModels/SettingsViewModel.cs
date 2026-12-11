using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Localization;
using Yuri.Rider.Settings;

namespace Yuri.Rider.ViewModels;

/// <summary>A weight of the font in the settings' list.</summary>
/// <param name="Weight">The weight.</param>
public sealed record FontWeightChoice(FontWeight Weight) {
    /// <summary>The weight's name in the app's language.</summary>
    public string Title => EditorSettings.NameOf(Weight);
}

/// <summary>
/// The settings window's view model (Views/SettingsWindow.axaml): the settings themselves (the pages are the window's
/// own: it keeps which of them is chosen) and the buttons. A change is given to the editors at once — the settings are
/// the app's own (<see cref="Editor" />), and <see cref="EditorAppearance" /> follows them — so OK keeps what was
/// changed and saves it, and Cancel puts back what it was when the window opened (<see cref="Restore" />).
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject {
    /// <summary>
    /// What the preview shows: a little of the C# the editors are for, in the font that is set.
    /// </summary>
    public const string PreviewText = "namespace Yuri.Rider;\n\npublic sealed class Program {\n    public static void Main() {\n        Console.WriteLine(\"Hello, 世界!\");\n    }\n}";

    private readonly Action _close;

    /// <summary>What the settings were when the window opened: Cancel puts them back.</summary>
    private readonly EditorSettings _before;

    /// <summary>Whether the fonts of this computer were read for the list already.</summary>
    private bool _fontsRead;

    /// <summary>The settings as they are changed: the app's own.</summary>
    public EditorSettings Editor { get; }

    /// <summary>Whether OK was chosen: the window then closes without putting anything back.</summary>
    public bool Confirmed { get; private set; }

    /// <summary>The weights a font can be given, in the order of the list.</summary>
    public IReadOnlyList<FontWeightChoice> Weights { get; } = EditorSettings.Weights.Select(weight => new FontWeightChoice(weight)).ToArray();

    /// <summary>What the list shows for a weight: the choice's name in the app's language (the list's text selector).</summary>
    public static Func<object?, string?> WeightText { get; } = choice => (choice as FontWeightChoice)?.Title;

    /// <summary>
    /// The fonts the list offers: the font that is set, and then — once read (<see cref="ReadFontsAsync" />) — the
    /// monospaced fonts installed on this computer.
    /// </summary>
    public ObservableCollection<string> FontFamilies { get; } = [];

    /// <summary>Creates the view model for the app's editor settings.</summary>
    /// <param name="close">Closes the window (what its buttons do).</param>
    /// <param name="editor">The app's editor settings, changed as the person changes them here.</param>
    public SettingsViewModel(Action close, EditorSettings editor) {
        _close = close;
        Editor = editor;
        _before = new EditorSettings();
        _before.CopyFrom(editor);
        FontFamilies.Add(editor.FontFamily);
        editor.PropertyChanged += OnEditorSettingChanged;
    }

    /// <summary>The font the editors are to use: one of <see cref="FontFamilies" />.</summary>
    public string? SelectedFontFamily {
        get => Editor.FontFamily;
        set {
            // (the list being replaced makes the list box's choice go: the font stays)
            if (value is { } family) {
                Editor.FontFamily = family;
            }
        }
    }

    /// <summary>The size of the editors' font, as the page's number field shows it.</summary>
    public decimal FontSize {
        get => (decimal)Editor.FontSize;
        set => Editor.FontSize = (double)value;
    }

    /// <summary>The height of the editors' lines as a multiple of the font's height, as the page's number field shows it.</summary>
    public decimal LineSpacing {
        get => (decimal)Editor.LineHeight;
        set => Editor.LineHeight = (double)value;
    }

    /// <summary>The weight of the editors' font, as the page's list shows it.</summary>
    public FontWeightChoice? SelectedWeight {
        get => Weights.FirstOrDefault(choice => choice.Weight == Editor.FontWeight);
        set {
            if (value is { } choice) {
                Editor.FontWeight = choice.Weight;
            }
        }
    }

    /// <summary>The font of the preview: the one that is set, as the editors are given it.</summary>
    public FontFamily PreviewFamily => EditorAppearance.FamilyOf(Editor.FontFamily);

    /// <summary>The height of the preview's lines, as the editors' lines are tall.</summary>
    public double PreviewLineHeight => Math.Round(Editor.FontSize * Math.Clamp(Editor.LineHeight, EditorSettings.MinLineHeight, EditorSettings.MaxLineHeight));

    /// <summary>
    /// Adds the monospaced fonts installed on this computer to the list (read away from the interface, once); the
    /// font that is set stays in it.
    /// </summary>
    public async Task ReadFontsAsync() {
        if (_fontsRead) {
            return;
        }

        _fontsRead = true;
        IReadOnlyList<string> installed;
        try {
            installed = await Task.Run(InstalledMonospacedFonts);
        } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) {
            // the fonts could not be read: the list keeps what it had
            return;
        }

        // The font that is set stays in the list (it may be one not every computer has); the others come around it,
        // one by one: the list box's choice must not be lost, as it is when a list is emptied and filled again.
        string current = Editor.FontFamily;
        var all = new List<string>(installed);
        if (!all.Contains(current)) {
            int sorted = 0;
            while (sorted < all.Count && string.Compare(all[sorted], current, StringComparison.CurrentCultureIgnoreCase) < 0) {
                sorted++;
            }

            all.Insert(sorted, current);
        }

        int at = 0;
        foreach (string family in all) {
            if (at < FontFamilies.Count && FontFamilies[at] == family) {
                at++;
            } else {
                FontFamilies.Insert(at, family);
                at++;
            }
        }

        while (at < FontFamilies.Count) {
            FontFamilies.RemoveAt(at);
        }
    }

    /// <summary>
    /// The fonts installed on this computer whose characters are all as wide: the ones code is set in. A font is
    /// known by what it says of itself, that it is fixed-pitch. The fonts are listed under one name each, however
    /// many Windows knows them by (a Chinese one as 隶书 and as LiSu), and by the name of the app's language where
    /// there is one.
    /// </summary>
    public static IReadOnlyList<string> InstalledMonospacedFonts() {
        var fontManager = FontManager.Current;
        var fonts = FontManager.Current.SystemFonts.ToArray();
        var found = new Dictionary<string, GlyphTypeface>(StringComparer.Ordinal);
        // A font may not be there the first time it is asked for: what was not found is asked for once more.
        for (var pass = 0; pass < 2; pass++) {
            foreach (var family in fonts) {
                if (found.ContainsKey(family.Name)) {
                    continue;
                }

                try {
                    if (fontManager.TryGetGlyphTypeface(new Typeface(family), out var glyphs) && glyphs.Metrics.IsFixedPitch) {
                        found[family.Name] = glyphs;
                    }
                } catch (Exception e) when (e is ArgumentException or InvalidOperationException) {
                    // a font that cannot be read is not offered
                }
            }
        }

        var names = new List<string>();
        foreach (var font in found.GroupBy(entry => (entry.Value.FamilyName, entry.Value.Weight, entry.Value.Style, entry.Value.Stretch))) {
            names.Add(NameInThisLanguage(font.Select(entry => entry.Key)));
        }

        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        return names;
    }

    /// <summary>
    /// The name a font's names give it in the app's language: the one written in the script of that language when
    /// there is one (隶书 in Chinese, not LiSu), else its longest — the one that is not abbreviated.
    /// </summary>
    private static string NameInThisLanguage(IEnumerable<string> names) {
        var all = names.ToArray();
        if (AppText.Language != AppLanguage.English) {
            if (all.FirstOrDefault(name => name.Any(character => character > '\u007F')) is { } local) {
                return local;
            }
        }

        return all.MaxBy(name => name.Length) ?? "";
    }
    /// <summary>Keeps what was changed, saves the settings, and closes the window.</summary>
    [RelayCommand]
    private void Ok() {
        Confirmed = true;
        AppSettings.Current.Save();
        _close();
    }

    /// <summary>Closes the window: what was changed is put back as it closes.</summary>
    [RelayCommand]
    private void Cancel() {
        _close();
    }

    /// <summary>
    /// Puts back what the settings were when the window opened, unless OK was chosen: the window calls it as it
    /// closes any other way (Cancel, Escape, its X).
    /// </summary>
    public void Restore() {
        if (!Confirmed) {
            Editor.CopyFrom(_before);
        }
    }

    /// <summary>The settings changed (here, or by OK or Cancel putting them back): what shows them says so.</summary>
    private void OnEditorSettingChanged(object? sender, PropertyChangedEventArgs e) {
        string? shown = e.PropertyName switch {
            nameof(EditorSettings.FontFamily) => nameof(SelectedFontFamily),
            nameof(EditorSettings.FontSize) => nameof(FontSize),
            nameof(EditorSettings.FontWeight) => nameof(SelectedWeight),
            nameof(EditorSettings.LineHeight) => nameof(LineSpacing),
            _ => null
        };
        if (shown is not null) {
            OnPropertyChanged(shown);
        }

        OnPropertyChanged(nameof(PreviewFamily));
        OnPropertyChanged(nameof(PreviewLineHeight));
    }
}

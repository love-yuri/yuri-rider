using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Yuri.Rider.Localization;

namespace Yuri.Rider.Settings;

/// <summary>
/// How the editors show their text — the font with its weight and size, the space between the lines — and whether
/// they save by themselves. The settings dialog (Views/SettingsWindow.axaml) changes these; <see cref="EditorAppearance" />
/// gives what changed to the editors at once; <see cref="AppSettings" /> keeps them between runs.
/// </summary>
public sealed partial class EditorSettings : ObservableObject {
    /// <summary>
    /// The editors' font unless another is set. Where it is not installed, the editors take the first of their theme's
    /// fonts that is.
    /// </summary>
    public const string DefaultFontFamily = "Cascadia Mono";

    /// <summary>The smallest size of the editors' font.</summary>
    public const double MinFontSize = 8;

    /// <summary>The largest size of the editors' font.</summary>
    public const double MaxFontSize = 40;

    /// <summary>The least height of a line, as a multiple of the font's own height: the lines touch.</summary>
    public const double MinLineHeight = 1;

    /// <summary>The most height of a line, as a multiple of the font's own height.</summary>
    public const double MaxLineHeight = 2;

    /// <summary>
    /// The weights the settings offer, from the lightest: what Windows names Regular and Bold, with the two weights
    /// between them the fonts of the web name Medium and SemiBold.
    /// </summary>
    public static readonly IReadOnlyList<FontWeight> Weights = [FontWeight.Normal, FontWeight.Medium, FontWeight.SemiBold, FontWeight.Bold];

    /// <summary>The editors' font: a font that is installed, as Avalonia names it.</summary>
    [ObservableProperty]
    public partial string FontFamily { get; set; } = DefaultFontFamily;

    /// <summary>The size of the editors' font.</summary>
    [ObservableProperty]
    public partial double FontSize { get; set; } = 14;

    /// <summary>The weight of the editors' font.</summary>
    [ObservableProperty]
    public partial FontWeight FontWeight { get; set; } = FontWeight.Normal;

    /// <summary>
    /// The height of a line as a multiple of the height of the font itself (the editors' default leaves a third of a
    /// line between two lines).
    /// </summary>
    [ObservableProperty]
    public partial double LineHeight { get; set; } = 1.35;

    /// <summary>
    /// Whether a document is written to its file by itself a moment after the person stopped typing
    /// (ViewModels/WorkspaceViewModel.cs).
    /// </summary>
    [ObservableProperty]
    public partial bool AutoSave { get; set; }

    /// <summary>The name of a weight of <see cref="Weights" /> in the app's language.</summary>
    /// <param name="weight">The weight.</param>
    public static string NameOf(FontWeight weight) {
        return AppText.Get(weight switch {
            FontWeight.Medium => AppTextKind.WeightMedium,
            FontWeight.SemiBold => AppTextKind.WeightSemiBold,
            FontWeight.Bold => AppTextKind.WeightBold,
            _ => AppTextKind.WeightNormal
        });
    }

    /// <summary>Makes this what <paramref name="other" /> is, telling what changed.</summary>
    /// <param name="other">The settings to take over.</param>
    public void CopyFrom(EditorSettings other) {
        FontFamily = other.FontFamily;
        FontSize = other.FontSize;
        FontWeight = other.FontWeight;
        LineHeight = other.LineHeight;
        AutoSave = other.AutoSave;
    }
}

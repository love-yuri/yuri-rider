using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Yuri.Rider.Models;

/// <summary>
/// The editor's font settings as the Settings page keeps them: the weights offered for the editor font, the fonts
/// to choose from, and how a choice reaches the code editor. The editor's typeface takes its weight from the
/// control's <see cref="Avalonia.Media.FontWeight" /> (the fork of TKCode.Arc reads it when it builds the typeface),
/// so a weight is a plain property value and the family stays the family.
/// </summary>
public static class EditorTypography {
    /// <summary>The font weights the Settings page offers, as AppSettings keeps them.</summary>
    public static readonly string[] Weights = ["Normal", "Medium", "SemiBold", "Bold"];

    /// <summary>The families the editor draws with: the app's code font first, then the system's monospaced fonts.</summary>
    /// <remarks>Every family is asked whether it is monospaced, which measures two glyphs in each; called once.</remarks>
    public static IReadOnlyList<string> FontChoices()
    {
        var choices = new List<string> { "Geist Mono" };
        foreach (FontFamily family in FontManager.Current.SystemFonts) {
            string name = family.Name;
            if (!choices.Contains(name) && IsMonospaced(family)) {
                choices.Add(name);
            }
        }

        return choices;
    }

    /// <summary>The family the editor draws with: <paramref name="family" />, or the app's code font when it is empty.</summary>
    /// <param name="family">The chosen family name, or empty for the app's code font.</param>
    public static FontFamily FamilyFor(string? family)
    {
        return new FontFamily(string.IsNullOrEmpty(family) ? "Geist Mono" : family);
    }

    /// <summary>The weight the editor draws with: the chosen one (see <see cref="Weights" />), or Normal.</summary>
    /// <param name="weight">The chosen weight name, or null for the default.</param>
    public static FontWeight WeightFor(string? weight)
    {
        return weight switch {
            "Medium" => FontWeight.Medium,
            "SemiBold" => FontWeight.SemiBold,
            "Bold" => FontWeight.Bold,
            _ => FontWeight.Normal,
        };
    }

    /// <summary>Whether the family's glyphs all take the same width, which makes it a font for code.</summary>
    private static bool IsMonospaced(FontFamily family)
    {
        var typeface = new Typeface(family);
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out _)) {
            return false;
        }

        // Monospaced fonts draw i and W in the same cell; proportional fonts do not.
        using var narrow = new TextLayout("i", typeface, 12, Brushes.Black);
        using var wide = new TextLayout("W", typeface, 12, Brushes.Black);
        return Math.Abs(narrow.WidthIncludingTrailingWhitespace - wide.WidthIncludingTrailingWhitespace) < 0.1;
    }
}

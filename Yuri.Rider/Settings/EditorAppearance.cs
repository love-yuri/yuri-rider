using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Yuri.Rider.Settings;

/// <summary>
/// Gives the editor's settings to the editors there are, as they change. The font with its size and weight, and the
/// height of the lines, are what the editors read from the resources <c>EditorFontFamily</c>,
/// <c>EditorFontSize</c>, <c>EditorFontWeight</c> and <c>EditorLineHeightRatio</c> (the editor's theme names the first
/// two and the last, App.axaml the weight): they are written here, above the theme, so every editor follows at once
/// and keeps where it is. The auto-save is read by the workspace.
/// </summary>
public static class EditorAppearance {
    /// <summary>The resource the editors take their font from.</summary>
    public const string FamilyKey = "EditorFontFamily";

    /// <summary>The resource the editors take the size of their font from.</summary>
    public const string SizeKey = "EditorFontSize";

    /// <summary>The resource the editors take the weight of their font from.</summary>
    public const string WeightKey = "EditorFontWeight";

    /// <summary>The resource the editors take the height of their lines from.</summary>
    public const string LineHeightKey = "EditorLineHeightRatio";

    /// <summary>Every resource a setting stands behind, in the order of <see cref="EditorSettings" />'s settings.</summary>
    public static readonly IReadOnlyList<string> Keys = [FamilyKey, SizeKey, WeightKey, LineHeightKey];

    /// <summary>The settings that are applied, once one is attached; null before.</summary>
    private static EditorSettings? s_attached;

    /// <summary>
    /// Applies <paramref name="settings" /> now, and from then on whenever one of its settings changes. Called once
    /// when the app starts; a host may call it for other settings (a preview of them).
    /// </summary>
    /// <param name="settings">The settings to apply.</param>
    public static void Attach(EditorSettings settings) {
        if (s_attached is { } previous) {
            previous.PropertyChanged -= OnSettingChanged;
        }

        s_attached = settings;
        settings.PropertyChanged += OnSettingChanged;
        foreach (string key in Keys) {
            Apply(key);
        }
    }

    /// <summary>
    /// The font family of <paramref name="family" /> as the editors are given it: the font itself, then the fonts
    /// that stand in for it where it is not installed, the editor's theme's own after them.
    /// </summary>
    /// <param name="family">The name of the font, as Avalonia names it.</param>
    public static FontFamily FamilyOf(string family) {
        var names = new List<string> { family.Trim() };
        foreach (string fallback in new[] { EditorSettings.DefaultFontFamily, "Consolas", "Courier New", "$Default" }) {
            if (!names.Contains(fallback, StringComparer.OrdinalIgnoreCase)) {
                names.Add(fallback);
            }
        }

        try {
            return new FontFamily(string.Join(", ", names));
        } catch (ArgumentException) {
            // not a name Avalonia can read: the default font
            return new FontFamily(string.Join(", ", names.Skip(1)));
        }
    }

    /// <summary>Applies the setting that stands behind <paramref name="key" /> (<see cref="Keys" />).</summary>
    private static void Apply(string key) {
        if (s_attached is not { } settings || Application.Current is not { } application) {
            return;
        }

        switch (key) {
            case FamilyKey:
                application.Resources[key] = FamilyOf(settings.FontFamily);
                break;
            case SizeKey:
                application.Resources[key] = Math.Clamp(settings.FontSize, EditorSettings.MinFontSize, EditorSettings.MaxFontSize);
                break;
            case WeightKey:
                application.Resources[key] = settings.FontWeight;
                break;
            case LineHeightKey:
                application.Resources[key] = Math.Clamp(settings.LineHeight, EditorSettings.MinLineHeight, EditorSettings.MaxLineHeight);
                break;
        }
    }

    private static void OnSettingChanged(object? sender, PropertyChangedEventArgs e) {
        if (e.PropertyName is nameof(EditorSettings.FontFamily)) {
            Apply(FamilyKey);
        } else if (e.PropertyName is nameof(EditorSettings.FontSize)) {
            Apply(SizeKey);
        } else if (e.PropertyName is nameof(EditorSettings.FontWeight)) {
            Apply(WeightKey);
        } else if (e.PropertyName is nameof(EditorSettings.LineHeight)) {
            Apply(LineHeightKey);
        }
    }
}

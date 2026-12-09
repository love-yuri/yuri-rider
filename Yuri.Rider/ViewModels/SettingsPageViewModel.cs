using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Settings;
using TKCode.Arc;
using TKCode.Arc.Localization;

namespace Yuri.Rider.ViewModels;

/// <summary>
/// The Settings page: the theme's appearance and accent, kept in step with changes made elsewhere, the C# language
/// server, and the code editor's font and saving. Everything here takes effect at once and is saved.
/// </summary>
public sealed partial class SettingsPageViewModel : ObservableObject {
    /// <summary>The theme's accent as the Settings page names it (see ThemeChoices).</summary>
    [ObservableProperty]
    public partial string? Accent { get; set; }

    /// <summary>The theme's appearance as the Settings page names it (see ThemeChoices).</summary>
    [ObservableProperty]
    public partial string? Appearance { get; set; }

    /// <summary>The language server to start, with its arguments; empty for the one found on the system.</summary>
    [ObservableProperty]
    public partial string? CSharpLanguageServer { get; set; }

    /// <summary>Whether the editor writes a file on its own shortly after typing stops.</summary>
    [ObservableProperty]
    public partial bool EditorAutoSave { get; set; }

    /// <summary>Whether the editor shows each problem's message at the end of its line (Error Lens).</summary>
    [ObservableProperty]
    public partial bool EditorInlineDiagnostics { get; set; }

    /// <summary>The editor's font family as the Settings page names it; empty for the app's code font.</summary>
    [ObservableProperty]
    public partial string EditorFont { get; set; } = "";

    /// <summary>The editor's font size, or null for the theme's default.</summary>
    [ObservableProperty]
    public partial int? EditorFontSize { get; set; }

    /// <summary>The editor's font weight (see <see cref="EditorTypography.Weights" />).</summary>
    [ObservableProperty]
    public partial string EditorFontWeight { get; set; } = "Normal";

    /// <summary>The space between the editor's lines, as a multiple of the font size (1.0–2.5).</summary>
    [ObservableProperty]
    public partial decimal EditorLineSpacing { get; set; }

    /// <summary>The choices of the editor font menu: the app's code font, then the system's monospaced fonts.</summary>
    public ObservableCollection<SelectOption> EditorFonts { get; } = [];

    /// <summary>The fonts behind <see cref="EditorFonts" />; the menu's labels follow the language.</summary>
    private readonly IReadOnlyList<string> _fonts = EditorTypography.FontChoices();

    /// <summary>Whether the page is showing the theme's state, which must not be applied back as a change.</summary>
    private bool _syncing;

    public SettingsPageViewModel()
    {
        ShowTheme(ArcTheme.State);
        CSharpLanguageServer = AppSettings.Current.CSharpLanguageServer;
        EditorAutoSave = AppSettings.Current.EditorAutoSave;
        EditorFont = AppSettings.Current.EditorFontFamily ?? "";
        EditorFontSize = AppSettings.Current.EditorFontSize;
        EditorFontWeight = AppSettings.Current.EditorFontWeight ?? "Normal";
        EditorLineSpacing = (decimal)AppSettings.Current.EditorLineSpacing;
        EditorInlineDiagnostics = AppSettings.Current.EditorInlineDiagnostics;
        ShowFonts();
        // The theme can also change from the top bar's switch. The page lives as long as the app (PageHost keeps it),
        // so the subscription does too; unsubscribe if you make pages that come and go.
        ArcTheme.Manager.StateChanged += (_, e) => ShowTheme(e.NewState);
        // The font menu's first choice names the app's code font in the language in use.
        ArcLanguage.Changed += (_, _) => ShowFonts();
    }

    partial void OnAppearanceChanged(string? value)
    {
        if (_syncing || !ThemeChoices.TryParseAppearance(value, out var appearance) ||
            appearance == ArcTheme.State.Appearance) {
            return;
        }

        // Only the appearance changes; the accent and every other theme setting stay.
        ArcTheme.Apply(t => t.Appearance(appearance));
    }

    partial void OnAccentChanged(string? value)
    {
        if (_syncing || !ThemeChoices.TryParseAccent(value, out var accent)) {
            return;
        }

        ArcTheme.Apply(t => t.Accent(accent));
    }

    partial void OnCSharpLanguageServerChanged(string? value)
    {
        // A project that is already open keeps the server it started with.
        AppSettings.Current.CSharpLanguageServer = value;
        AppSettings.Current.Save();
    }

    partial void OnEditorAutoSaveChanged(bool value)
    {
        AppSettings.Current.EditorAutoSave = value;
        AppSettings.Current.Save();
    }

    partial void OnEditorFontChanged(string value)
    {
        AppSettings.Current.EditorFontFamily = string.IsNullOrEmpty(value) ? null : value;
        AppSettings.Current.Save();
    }

    partial void OnEditorFontSizeChanged(int? value)
    {
        AppSettings.Current.EditorFontSize = value;
        AppSettings.Current.Save();
    }

    partial void OnEditorFontWeightChanged(string value)
    {
        AppSettings.Current.EditorFontWeight = value == "Normal" ? null : value;
        AppSettings.Current.Save();
    }

    partial void OnEditorLineSpacingChanged(decimal value)
    {
        AppSettings.Current.EditorLineSpacing = (double)value;
        AppSettings.Current.Save();
        // The open editors follow at once: the line height is the font size times this ratio.
        AppSettings.ApplyLineSpacing();
    }

    partial void OnEditorInlineDiagnosticsChanged(bool value)
    {
        AppSettings.Current.EditorInlineDiagnostics = value;
        AppSettings.Current.Save();
    }

    /// <summary>Shows the theme's appearance and accent on the page.</summary>
    private void ShowTheme(ArcThemeState state)
    {
        _syncing = true;
        Appearance = state.Appearance.ToString();
        Accent = ThemeChoices.AccentName(state.Accent);
        _syncing = false;
    }

    /// <summary>Fills the editor font menu: the app's code font, then the system's monospaced fonts by name.</summary>
    private void ShowFonts()
    {
        EditorFonts.Clear();
        EditorFonts.Add(new SelectOption { Label = AppLangResources.Get(AppLangResourceKind.FontDefault), Value = "" });
        foreach (string font in _fonts) {
            EditorFonts.Add(new SelectOption { Label = font, Value = font });
        }
    }
}

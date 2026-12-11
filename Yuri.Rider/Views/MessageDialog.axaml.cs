using Avalonia.Controls;
using Avalonia.Input;
using Yuri.Rider.Controls;

namespace Yuri.Rider.Views;

/// <summary>
/// A question or a message with its buttons, shown over the main window (Views/MessageDialog.axaml) in a window of
/// the app's own frame (a <see cref="ChromeWindow" /> with its title bar: the question as the title, a close button):
/// the message, and Arc's buttons at the right — the dismissive ones in the secondary weight, the default one in the
/// primary one. <see cref="ShowAsync" /> completes with the value of the button chosen, or with null when the dialog
/// was dismissed (Escape, its X).
/// </summary>
public partial class MessageDialog : ChromeWindow {
    /// <summary>The constructor the XAML loader looks for; a dialog is made by the other constructor.</summary>
    public MessageDialog() : this("", "", []) {
    }

    /// <summary>Creates the dialog; <see cref="ShowAsync" /> shows it and answers with the button chosen.</summary>
    public MessageDialog(string title, string message, IReadOnlyList<DialogButton> buttons) {
        InitializeComponent();
        Title = title;
        Message.Text = message;
        foreach (DialogButton button in buttons) {
            // The default button is the primary one (Enter chooses it); the others are secondary.
            var control = new ArcButton {
                Content = button.Text,
                MinWidth = 84,
                Variant = button.IsDefault ? ButtonVariant.Primary : ButtonVariant.Secondary,
                IsDefault = button.IsDefault
            };

            control.Click += (_, e) => {
                e.Handled = true;
                Close(button.Value);
            };
            Buttons.Children.Add(control);
        }

        // Without a cancel button of its own, the dialog ends Escape itself: as a dismissal, which is no choice.
        KeyDown += (_, e) => {
            if (e.Key == Key.Escape) {
                e.Handled = true;
                Close(null);
            }
        };
    }

    /// <summary>One of the dialog's buttons.</summary>
    /// <param name="Text">The button's text.</param>
    /// <param name="Value">What the dialog closes with when the button is chosen.</param>
    /// <param name="IsDefault">Whether the button is the primary one, and Enter chooses it.</param>
    public sealed record DialogButton(string Text, object? Value, bool IsDefault = false);

    /// <summary>
    /// Shows the dialog over <paramref name="owner" />; completes with the value of the button chosen, or with null
    /// when it was dismissed. The dialog looks as the window it floats over does. <paramref name="owner" /> being no
    /// window (a preview, a test host), nothing is shown.
    /// </summary>
    public static Task<object?> ShowAsync(TopLevel owner, string title, string message, params DialogButton[] buttons) {
        return owner is Window window
            ? new MessageDialog(title, message, buttons) { RequestedThemeVariant = window.ActualThemeVariant }.ShowDialog<object?>(window)
            : Task.FromResult<object?>(null);
    }
}

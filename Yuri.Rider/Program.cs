using Avalonia;

namespace Yuri.Rider;

internal static class Program {
    // Avalonia is not ready until Main runs: do not use any Avalonia API before BuildAvaloniaApp().
    [STAThread]
    public static void Main(string[] args) {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by the XAML previewer of your IDE. The theme and the styles are in App.axaml.
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
    }
}

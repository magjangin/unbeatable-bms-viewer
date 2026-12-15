using Avalonia;
using UnbeatableBmsViewer.Services;

namespace UnbeatableBmsViewer;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--verify")
        {
            string root = args.Length > 1 ? args[1] : UnbeatableScanner.DefaultGamePath;
            string query = args.Length > 2 ? args[2] : "";
            UnbeatableScanner.RunVerifyCli(root, query);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

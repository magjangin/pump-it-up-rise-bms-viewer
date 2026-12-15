using Avalonia;
using PiuRiseBmsViewer.Services;

namespace PiuRiseBmsViewer;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--verify")
        {
            string root = args.Length > 1 ? args[1] : PiuRiseScanner.GetDefaultGamePath();
            string songId = args.Length > 2 ? args[2] : "10001";
            PiuRiseScanner.RunVerifyCli(root, songId);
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

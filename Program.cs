using System;
using System.Linq;
using Avalonia;
using Tarea.Services;

namespace Tarea;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
#if DEBUG
        // Test mode exists only in Debug builds, so releases never include it
        if (args.Contains("--test"))
            DataService.UseTestData(fresh: args.Contains("--fresh"));
#endif
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}

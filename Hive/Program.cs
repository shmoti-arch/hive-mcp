using Avalonia;
using System;
using System.Linq;
using System.Threading.Tasks;
using Hive.Mcp;

namespace Hive;

class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        var mcp = args.Length > 0 && args[0] == "--mcp";
        HiveLog.Start(mcp ? "MCP" : "desktop");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception) HiveLog.Error("Unhandled exception", exception);
        };
        TaskScheduler.UnobservedTaskException += (_, e) => HiveLog.Error("Unobserved task", e.Exception);
        if (mcp)
            return HiveMcpServer.RunAsync(args.Skip(1).ToArray()).GetAwaiter().GetResult();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}

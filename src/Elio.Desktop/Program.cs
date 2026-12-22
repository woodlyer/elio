using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Elio.Connections;
using Elio.Core;
using Elio.UI;

namespace Elio.Desktop;

internal static partial class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Where this copy keeps what it has, which its build decided: beside itself when it was built to travel
        // with its data, and under the current user otherwise. Told before anything asks for the folder.
        ElioPaths.KeptBesideTheProgram = ProgramBuildSettings.PreserveDataBesideTheProgram;

        // A line to begin with, so that a trace file says at once whether tracing is on at all.
        Elio.UI.UiTrace.Note($"started {typeof(Program).Assembly.GetName().Version} ({Environment.ProcessId})");

        // No window in this mode: an AI tool started Elio to talk to it over its input and output.
        if (args.Contains("--mcp"))
        {
            Environment.ExitCode = McpServer.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput()).GetAwaiter().GetResult();
            return;
        }

        // No window in this mode either: this copy keeps local shells running while windows come and go.
        if (args.Contains(ShellHost.Argument))
        {
            Environment.ExitCode = ShellHost.Run();
            return;
        }

        // What the command line asks for: a server, a workspace, a link, or only Elio itself.
        LaunchRequest request = LaunchRequest.Parse(args);
        switch (request.Kind)
        {
            case LaunchKind.Help:
                Print(LaunchRequest.Usage);
                return;
            case LaunchKind.Version:
                Print("Elio " + (UpdateCheck.Running is { } version ? version.ToString(3) : "?") + "\n");
                return;
            case LaunchKind.Invalid:
                Print("elio: " + request.Error + "\n\n" + LaunchRequest.Usage, error: true);
                Environment.ExitCode = 2;
                return;
        }

        // A copy started by an update waits for the old one to finish closing, so that it does not take that one for a
        // copy to hand its launch to, and clears away what the update left.
        UpdateInstaller.AfterUpdate(args);

        // A copy that is already running takes this launch: a new tab, or whatever the command line asked for.
        if (SingleInstance.TryHandOver(request)) return;

        Window? main = null;
        App.WindowOpened += window =>
        {
            window.Icon = AppIcon.Create();
            if (OperatingSystem.IsWindows()) AttachAltF4Close(window);
            if (main is not null) return;

            main = window;

            // Set once the app is up: AppServices is not touched before Avalonia is, since some of what it holds needs it.
            AppServices.Links = LinkRegistration.ForThisPlatform();
            SingleInstance.Listen(later => Dispatcher.UIThread.Post(() =>
            {
                ComeForward(window);
                AppServices.Launch(later);
            }));

            // The window is up and listening, so what this launch asked for can be done now. A first launch with
            // nothing asked for shows the window as it is.
            if (request.Kind != LaunchKind.NewTab) AppServices.Launch(request);

            if (AppServices.Settings.SummonKey is not { Length: > 0 } keys) return;

            // The window can be sent away, so there has to be another way back to it than the key.
            AddTrayIcon(window);
            if (OperatingSystem.IsWindows()) SummonKey.Attach(window, keys, AppServices.Settings.SummonFromTop);
        };

        App.AttentionWanted += window =>
        {
            if (OperatingSystem.IsWindows()) TaskbarAttention.Ask(window);
        };

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void AttachAltF4Close(Window window)
    {
        window.Opened += (_, _) =>
        {
            Win32Properties.AddWndProcHookCallback(window, (nint _, uint message, nint wParam, nint lParam, ref bool handled) =>
            {
                const uint WmSysKeyDown = 0x0104;
                const nint VkF4 = 0x73;
                const nint VkProcessKey = 0xE5;
                const int ScanF4 = 0x3E;

                bool altDown = ((long)lParam & (1L << 29)) != 0;
                int scanCode = (int)(((long)lParam >> 16) & 0xFF);
                if (message == WmSysKeyDown && altDown && (wParam == VkF4 || (wParam == VkProcessKey && scanCode == ScanF4)))
                {
                    handled = true;
                    Dispatcher.UIThread.Post(window.Close);
                    return 0;
                }

                return 0;
            });
        };
    }

    private static void ComeForward(Window window)
    {
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>
    /// Writes to the console Elio was started from. On Windows Elio is a windowed program, which has no console of its
    /// own, so it borrows the one it was started from, if any.
    /// </summary>
    private static void Print(string text, bool error = false)
    {
        if (OperatingSystem.IsWindows()) AttachConsole(AttachParentProcess);
        (error ? Console.Error : Console.Out).Write(text);
    }

    private const int AttachParentProcess = -1;

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    private static void AddTrayIcon(Window window)
    {
        if (Application.Current is not Application app) return;

        var show = new NativeMenuItem(L.T("Show or hide Elio"));
        show.Click += (_, _) =>
        {
            if (window.IsVisible && window.IsActive) window.Hide();
            else ComeForward(window);
        };
        var quit = new NativeMenuItem(L.T("Quit"));
        quit.Click += (_, _) => (app.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();

        var tray = new TrayIcon { Icon = AppIcon.Create(), ToolTipText = "Elio", Menu = new NativeMenu { Items = { show, quit } } };
        tray.Clicked += (_, _) => ComeForward(window);
        TrayIcon.SetIcons(app, [tray]);
    }

    // Also called by the Avalonia designer.
    // Software rendering + RedirectionSurface on Windows avoids loading ANGLE/D3D11/GPU shader compilers (~150-200 MB
    // saved, matching native Win32 terminals) and eliminates WinUIComposition/DirectComposition stale-frame flashes.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.Software],
            CompositionMode = [Win32CompositionMode.RedirectionSurface],
        })
        .LogToTrace();
}

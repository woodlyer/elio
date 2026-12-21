using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Elio.UI;

public partial class MainWindow : Window
{
    public MainView View { get; } = new();

    public MainWindow()
    {
        InitializeComponent();

        // Where the system can blur what is behind the window, the sidebar lets it show through. The rest
        // of the window paints itself, so nothing depends on the blur being there.
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        TransparencyBackgroundFallback = ElioColors.Window;
        ShowBackdrop();
        Content = View;
        View.Workspace.DetachTab = MoveToNewWindow;
        Activated += (_, _) =>
        {
            AppServices.Sync.OnActivated();
            if (View.Workspace.CurrentTab is not null && FocusManager?.GetFocusedElement() is null)
                View.Workspace.FocusActive();
        };

        // Give keyboard focus straight to the active terminal when tabs were restored; otherwise clear focus so
        // the search box does not show a focus ring on the welcome screen.
        Opened += (_, _) =>
        {
            if (View.Workspace.CurrentTab is not null) View.Workspace.FocusActive();
            else FocusManager?.Focus(null);
        };

        if (OperatingSystem.IsWindows())
        {
            AddHandler(KeyDownEvent, (_, e) =>
            {
                if ((e.Key == Key.F4 || e.PhysicalKey == PhysicalKey.F4)
                    && e.KeyModifiers.HasFlag(KeyModifiers.Alt)
                    && !e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    e.Handled = true;
                    Close();
                }
            }, RoutingStrategies.Tunnel);
        }
    }

    protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty) ShowBackdrop();
    }

    // Without a backdrop from the system the window has to be its own, or the sidebar's tint would lie on nothing.
    // Mica is already a calm, even surface. A plain blur is whatever is behind the window, so it gets a layer
    // of the window's color over it first: the sidebar's text must stay readable over a bright wallpaper.
    // Anything else counts as no backdrop: a Linux desktop that cannot blur still reports Transparent, which would
    // put the wallpaper, sharp, behind the sidebar's text.
    private void ShowBackdrop()
    {
        WindowTransparencyLevel level = ActualTransparencyLevel;
        Background = level == WindowTransparencyLevel.Mica ? ElioColors.Transparent
            : level == WindowTransparencyLevel.AcrylicBlur ? new Avalonia.Media.SolidColorBrush(ElioColors.ColorOf(ElioColors.Window), 0.6)
            : ElioColors.Window;
    }

    private void MoveToNewWindow(WorkspaceTab tab)
    {
        var window = new MainWindow { Width = Width, Height = Height };
        App.AnnounceWindow(window);
        window.View.Workspace.Adopt(View.Workspace.Release(tab));
        window.Show();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;

        // Only the last window's tabs are worth bringing back. Closing a secondary window means closing its tabs.
        if (WorkspaceView.All.Count == 1) AppServices.SaveLayout();
        _ = CloseAndRecordAsync();
    }

    private async Task CloseAndRecordAsync()
    {
        bool others = WorkspaceView.All.Count > 1;
        await View.Workspace.CloseAllAsync();
        if (others) AppServices.SaveLayout();
    }
}

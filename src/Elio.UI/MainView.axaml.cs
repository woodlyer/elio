using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Elio.Core;
using Elio.UI.Files;

namespace Elio.UI;

public partial class MainView : UserControl
{
    private const double TitleBarHeight = 32;
    private const double MenuBarHeight = 28;
    private const double CaptionButtonsWidth = 140;
    private const double RailWidth = 38;
    private const double SidebarWidth = 250;
    private const double SftpSidebarWidth = 300;
    private const double PhoneDrawerWidth = 300;
    private const double DefaultFontSize = 14;

    private enum SidebarMode { Servers, Sftp }

    private SidebarMode _sidebarMode = SidebarMode.Servers;
    private readonly Dictionary<Guid, FilesView> _sidebarFiles = [];
    private Guid? _sidebarFilesHostId;
    private Grid? _wide;
    private TextBlock? _windowTitle;
    private TextBox? _quickConnect;
    private Border? _quickConnectBar;
    private Panel? _sidebarContainer;
    private Grid? _sidebarSftpPanel;
    private TextBlock? _sidebarSftpTitle;
    private ContentControl? _sidebarSftpBody;
    private GridSplitter? _sidebarSplitter;
    private Button? _railServers;
    private Button? _railSftp;
    private Border? _railServersMark;
    private Border? _railSftpMark;

    public DialogHost Dialogs { get; } = new();

    public WorkspaceView Workspace { get; }

    public HostListView HostList { get; }

    public MainView()
    {
        InitializeComponent();

        // Arabic and Persian read from the right, and the whole layout mirrors with them.
        FlowDirection = L.RightToLeft ? Avalonia.Media.FlowDirection.RightToLeft : Avalonia.Media.FlowDirection.LeftToRight;

        Workspace = new WorkspaceView(Dialogs) { RunCommand = Run };
        StartPlugins();
        HostList = new HostListView(Dialogs);
        Workspace.FindHost = HostList.Find;
        Workspace.ActiveHostChanged += host =>
        {
            UpdateWindowTitle(host);
            if (_sidebarMode == SidebarMode.Sftp && AppServices.Settings.SidebarVisible)
                _ = ShowSidebarSftpForAsync(host, interactive: false);
        };
        Workspace.RemoteDirectoryChanged += (host, path) =>
        {
            if (_sidebarFiles.TryGetValue(host.Id, out FilesView? files) && files.Remote.CurrentPath != path)
                _ = files.Remote.NavigateAsync(path);
        };

        // Not on a phone, where giving the terminal the keyboard brings the on-screen one up.
        if (!AppServices.MobileLayout) Dialogs.KeyboardHome = Workspace.FocusActive;
        HostList.ConnectRequested += host => _ = Workspace.OpenAsync(host);
        HostList.ActionRequested += Run;
        HostList.FilesRequested += host => _ = Workspace.OpenFilesAsync(host);
        HostList.Localtonet.ConnectRequested += host => _ = Workspace.OpenAsync(host);
        HostList.Localtonet.FilesRequested += host => _ = Workspace.OpenFilesAsync(host);
        HostList.FilesWithAnotherRequested += host => _ = OpenFilesWithAnotherAsync(host);
        HostList.Localtonet.FilesWithAnotherRequested += host => _ = OpenFilesWithAnotherAsync(host);
        HostList.OpenManyRequested += hosts =>
        {
            _ = Workspace.OpenGridAsync(hosts);
            HostList.ClearSelection();
        };
        HostList.RunManyRequested += (hosts, command) => _ = RunOnManyFilledAsync(hosts, command);
        HostList.SnippetRequested += snippet => _ = RunSnippetAsync(snippet);
        HostList.DockerRequested += host => _ = ShowRemoteDockerAsync(host);
        OpenServerCopy = (original, copy) => Workspace.OpenCopyAsync(original, copy);
        HostList.Localtonet.OpenSync = ShowSyncAsync;
        AppServices.LaunchRequested += HandleLaunch;
        Elio.Connections.ProxyCommand.Approve = ApproveProxyCommandAsync;
        Elio.Connections.PasswordManagers.AskBitwardenPassword = async _ =>
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Dialogs.AskSecretAsync("Bitwarden", L.T("Bitwarden is locked. Its master password unlocks it for as long as Elio runs; it is given to the bw tool and not kept."), offerRemember: false)) is { } answer
                ? answer.Secret
                : null;

        // AI tools work in a process of their own; this is how the window gets to say what they did.
        if (!AppServices.MobileLayout)
        {
            // The line says that something happened; the column it opens shows the commands and what they printed.
            AiRuns.Watch();
            AiActivity.Watch(command =>
            {
                if (Workspace.AiPanelOpen) return;
                Workspace.ShowNotice(
                    L.T("An AI tool ran a command on {0}: {1}", command.Server, command.Command),
                    L.T("Show all"),
                    Workspace.ShowAiPanel);
            });
        }
        if (AppServices.TakePendingLaunch() is { } waiting) HandleLaunch(waiting);

        FontFamily = ElioStyle.Font;
        FontSize = ElioStyle.BaseFontSize;

        // A window paints what is behind this view, and may let the desktop show through. A phone has no window.
        if (AppServices.MobileLayout) Background = ElioColors.Window;

        Root.Children.Add(AppServices.MobileLayout ? PhoneLayout() : WideLayout());
        Root.Children.Add(Dialogs);

        // Last, so it lies over everything, an open dialog included.
        AddLockScreen();
    }

    private Grid WideLayout()
    {
        bool open = AppServices.Settings.SidebarVisible;

        Control titleBar = BuildTitleBar();
        Control menuBar = BuildMenuBar();

        _quickConnect = new TextBox
        {
            PlaceholderText = L.T("Quick connect..."),
            FontSize = 12,
            MinHeight = 26,
            Height = 26,
            Padding = new Thickness(8, 3, 8, 3),
            VerticalContentAlignment = VerticalAlignment.Center,
            Tag = "quick-connect",
        };
        _quickConnect.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter) return;
            e.Handled = true;
            SubmitQuickConnect();
        };
        _quickConnectBar = new Border
        {
            Height = 34,
            Padding = new Thickness(6, 4, 6, 4),
            Background = ElioColors.Chrome,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            IsVisible = open,
            Child = _quickConnect,
        };

        (Control railBtnServers, Border markServers, Button btnServers) = MakeRailButton(ElioStyle.IconDevices, L.T("Servers"), "rail-servers", () => SelectSidebar(SidebarMode.Servers));
        (Control railBtnSftp, Border markSftp, Button btnSftp) = MakeRailButton(ElioStyle.IconSubfolders, L.T("SFTP files"), "rail-sftp", () => SelectSidebar(SidebarMode.Sftp));
        _railServers = btnServers;
        _railSftp = btnSftp;
        _railServersMark = markServers;
        _railSftpMark = markSftp;

        var rail = new Border
        {
            Background = ElioColors.Chrome,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(0, 8, 0, 8),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { railBtnServers, railBtnSftp },
            },
        };

        _sidebarSftpTitle = new TextBlock
        {
            Text = L.T("SFTP files"),
            FontSize = 12,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = ElioColors.TextMuted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        var sftpHeader = new Border
        {
            Height = 32,
            Padding = new Thickness(12, 0, 8, 0),
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = ElioColors.Chrome,
            Child = _sidebarSftpTitle,
        };
        _sidebarSftpBody = new ContentControl { Content = SftpPlaceholder() };
        _sidebarSftpPanel = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            IsVisible = false,
            Background = ElioColors.Window,
        };
        Grid.SetRow(sftpHeader, 0);
        Grid.SetRow(_sidebarSftpBody, 1);
        _sidebarSftpPanel.Children.Add(sftpHeader);
        _sidebarSftpPanel.Children.Add(_sidebarSftpBody);

        _sidebarContainer = new Panel
        {
            IsVisible = open,
            Children = { HostList, _sidebarSftpPanel },
        };

        _sidebarSplitter = new GridSplitter
        {
            Background = ElioColors.Border,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            IsVisible = open,
        };

        // Main body: Col 0 = rail, Col 1 = sidebar, Col 2 = splitter, Col 3 = workspace.
        // Row 0 of Col 0+1 holds Quick connect (aligned with the 34px tab bar on the right).
        var body = new Grid
        {
            ColumnDefinitions = Sides(open, _sidebarMode),
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        Grid.SetRow(_quickConnectBar, 0);
        Grid.SetColumn(_quickConnectBar, 0);
        Grid.SetColumnSpan(_quickConnectBar, 2);

        Grid.SetRow(rail, 1);
        Grid.SetColumn(rail, 0);

        Grid.SetRow(_sidebarContainer, 1);
        Grid.SetColumn(_sidebarContainer, 1);

        Grid.SetRow(_sidebarSplitter, 0);
        Grid.SetRowSpan(_sidebarSplitter, 2);
        Grid.SetColumn(_sidebarSplitter, 2);

        Grid.SetRow(Workspace, 0);
        Grid.SetRowSpan(Workspace, 2);
        Grid.SetColumn(Workspace, 3);

        body.Children.Add(_quickConnectBar);
        body.Children.Add(rail);
        body.Children.Add(_sidebarContainer);
        body.Children.Add(_sidebarSplitter);
        body.Children.Add(Workspace);
        _wide = body;
        UpdateRailChrome();

        var outer = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        Grid.SetRow(titleBar, 0);
        Grid.SetRow(menuBar, 1);
        Grid.SetRow(body, 2);
        outer.Children.Add(titleBar);
        outer.Children.Add(menuBar);
        outer.Children.Add(body);
        return outer;
    }

    private Control BuildTitleBar()
    {
        _windowTitle = new TextBlock
        {
            Text = "Elio",
            FontSize = 12.5,
            FontWeight = Avalonia.Media.FontWeight.Medium,
            Foreground = ElioColors.Text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };

        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { ElioStyle.Icon(ElioStyle.IconTerminal, ElioColors.Accent, 14, 1.8), _windowTitle },
        };

        var bar = new Border
        {
            Height = TitleBarHeight,
            Background = ElioColors.Chrome,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 0, OperatingSystem.IsWindows() ? CaptionButtonsWidth : 12, 0),
            Child = left,
        };

        bar.PointerPressed += (_, e) =>
        {
            if (TopLevel.GetTopLevel(this) is not Window window) return;

            if (e.ClickCount == 2)
            {
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                e.Handled = true;
                return;
            }

            if (e.ClickCount == 1) window.BeginMoveDrag(e);
        };

        return bar;
    }

    private void UpdateWindowTitle(HostEntry? host)
    {
        string title = host is null ? "Elio" : $"{host.Name} - Elio";
        if (_windowTitle is not null) _windowTitle.Text = title;
        if (TopLevel.GetTopLevel(this) is Window window) window.Title = title;
    }

    private Control BuildMenuBar()
    {
        MenuItem Item(string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => action();
            return item;
        }

        MenuItem Top(string text, params object[] children)
        {
            var item = new MenuItem { Header = text, FontSize = 12.5, Padding = new Thickness(9, 3) };
            foreach (object child in children) item.Items.Add(child);
            return item;
        }

        var menu = new Menu
        {
            Background = ElioColors.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Items =
            {
                Top(L.T("Terminal"),
                    Item(L.T("New tab"), () => Run("new-tab")),
                    Item(L.T("Local shell"), () => Run("local-shell")),
                    Item(L.T("Reopen closed tab"), Workspace.ReopenClosedTab),
                    new Separator(),
                    Item(L.T("Split horizontally"), () => Workspace.SplitActive(Orientation.Horizontal)),
                    Item(L.T("Split vertically"), () => Workspace.SplitActive(Orientation.Vertical)),
                    new Separator(),
                    Item(L.T("Find"), Workspace.FindInActive),
                    Item(L.T("Clear screen"), Workspace.ClearActive),
                    Item(L.T("Turn broadcast input on / off"), Workspace.ToggleBroadcast),
                    new Separator(),
                    Item(L.T("Close pane"), () => _ = Workspace.CloseActivePaneAsync()),
                    Item(L.T("Quit"), () => (TopLevel.GetTopLevel(this) as Window)?.Close())),
                Top(L.T("Sessions"),
                    Item(L.T("Add server"), () => Run("add-server")),
                    Item(L.T("Quick connect..."), FocusQuickConnect),
                    new Separator(),
                    Item(L.T("Import OpenSSH config"), () => Run("import-ssh")),
                    Item(L.T("SFTP files"), () => SelectSidebar(SidebarMode.Sftp))),
                Top(L.T("View"),
                    Item(L.T("Show or hide the server list"), ToggleSidebar),
                    Item(L.T("Servers"), () => SelectSidebar(SidebarMode.Servers)),
                    Item(L.T("SFTP files"), () => SelectSidebar(SidebarMode.Sftp)),
                    new Separator(),
                    Item(L.T("Larger text"), () => Run("font-larger")),
                    Item(L.T("Smaller text"), () => Run("font-smaller")),
                    Item(L.T("Reset text size"), () => Run("font-reset"))),
                Top(L.T("Tools"),
                    Item(L.T("Keychain"), () => Run("keychain")),
                    Item(L.T("Command palette"), () => Run("palette")),
                    Item(L.T("Keyboard shortcuts"), () => Run("shortcuts"))),
                Top(L.T("Settings"),
                    Item(L.T("Preferences"), () => Run("settings"))),
                Top(L.T("Help"),
                    Item(L.T("Keyboard shortcuts"), () => Run("shortcuts")),
                    Item(L.T("About Elio"), () => _ = ShowAboutAsync())),
            },
        };

        return new Border
        {
            Height = MenuBarHeight,
            Background = ElioColors.Chrome,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(4, 0),
            Child = menu,
        };
    }

    private void FocusQuickConnect()
    {
        if (_wide is null || _quickConnect is null) return;
        if (!AppServices.Settings.SidebarVisible)
        {
            AppServices.Settings.SidebarVisible = true;
            ApplySidebarVisibility();
            AppServices.SaveSettings();
        }
        _quickConnect.Focus();
        _quickConnect.SelectAll();
    }

    private void SubmitQuickConnect()
    {
        if (_quickConnect is null) return;
        string raw = _quickConnect.Text?.Trim() ?? string.Empty;
        if (raw.Length == 0) return;

        // Match an existing saved server by name or address first.
        HostEntry? saved = HostList.Hosts.FirstOrDefault(h =>
            h.Name.Equals(raw, StringComparison.OrdinalIgnoreCase)
            || h.Address.Equals(raw, StringComparison.OrdinalIgnoreCase));
        if (saved is not null)
        {
            _quickConnect.Text = string.Empty;
            _ = Workspace.OpenAsync(saved);
            return;
        }

        // Parse [ssh://][user@]host[:port]
        string spec = raw.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase) ? raw[6..] : raw;
        string user = Environment.UserName;
        int at = spec.IndexOf('@');
        if (at > 0)
        {
            user = spec[..at].Trim();
            spec = spec[(at + 1)..];
        }
        if (string.IsNullOrWhiteSpace(user)) user = "root";

        int port = 22;
        string host = spec;
        int colon = spec.LastIndexOf(':');
        if (colon > 0 && int.TryParse(spec[(colon + 1)..], out int parsedPort) && parsedPort is >= 1 and <= 65535)
        {
            host = spec[..colon];
            port = parsedPort;
        }
        host = host.Trim();
        if (host.Length == 0) return;

        var entry = new HostEntry
        {
            Kind = HostKind.Ssh,
            Name = host,
            Address = host,
            Port = port,
            User = user,
        };
        _quickConnect.Text = string.Empty;
        _ = Workspace.OpenAsync(entry);
    }

    private Task ShowAboutAsync()
    {
        string version = UpdateCheck.Running is { } v ? v.ToString(3) : "1.0";
        return Dialogs.ShowMessageAsync(L.T("About Elio"), $"Elio {version}\nSSH / SFTP / Telnet / Serial / Local terminal");
    }

    private static (Control Container, Border Indicator, Button Button) MakeRailButton(string iconPath, string tip, string tag, Action click)
    {
        var indicator = new Border
        {
            Width = 3,
            Height = 18,
            CornerRadius = new CornerRadius(1.5),
            Background = ElioColors.Accent,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        Button button = ElioStyle.IconButton(ElioStyle.Icon(iconPath, ElioColors.Text, 17, 1.6), tip, 30);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        button.Tag = tag;
        button.Click += (_, _) => click();
        var host = new Grid { Height = 34, Children = { indicator, button } };
        return (host, indicator, button);
    }

    private static Control SftpPlaceholder() => new TextBlock
    {
        Text = L.T("Connect to an SSH server to browse its files here."),
        Foreground = ElioColors.TextMuted,
        FontSize = 12.5,
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        TextAlignment = Avalonia.Media.TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(18),
    };

    // The columns of a wide window: far-left icon rail, switchable sidebar (servers or SFTP), splitter, and workspace.
    private static ColumnDefinitions Sides(bool sidebar, SidebarMode mode)
    {
        double width = mode == SidebarMode.Sftp ? SftpSidebarWidth : SidebarWidth;
        return new ColumnDefinitions(sidebar ? $"{RailWidth},{width},1,*" : $"{RailWidth},0,0,*");
    }

    private void SelectSidebar(SidebarMode mode)
    {
        if (_wide is null) return;

        bool wasOpen = AppServices.Settings.SidebarVisible;
        if (wasOpen && _sidebarMode == mode)
        {
            ToggleSidebar();
            return;
        }

        _sidebarMode = mode;
        AppServices.Settings.SidebarVisible = true;
        ApplySidebarVisibility();
        AppServices.SaveSettings();

        if (mode == SidebarMode.Sftp)
            _ = ShowSidebarSftpForAsync(Workspace.ActiveHost, interactive: true);
        else
            Workspace.FocusActive();
    }

    private void ApplySidebarVisibility()
    {
        if (_wide is null || _sidebarContainer is null || _sidebarSftpPanel is null || _sidebarSplitter is null) return;

        bool show = AppServices.Settings.SidebarVisible;
        if (_quickConnectBar is not null) _quickConnectBar.IsVisible = show;
        _sidebarContainer.IsVisible = show;
        _sidebarSplitter.IsVisible = show;
        HostList.IsVisible = show && _sidebarMode == SidebarMode.Servers;
        _sidebarSftpPanel.IsVisible = show && _sidebarMode == SidebarMode.Sftp;
        _wide.ColumnDefinitions = Sides(show, _sidebarMode);
        UpdateRailChrome();
    }

    private void UpdateRailChrome()
    {
        bool show = AppServices.Settings.SidebarVisible;
        bool onServers = show && _sidebarMode == SidebarMode.Servers;
        bool onSftp = show && _sidebarMode == SidebarMode.Sftp;

        if (_railServersMark is not null) _railServersMark.IsVisible = onServers;
        if (_railSftpMark is not null) _railSftpMark.IsVisible = onSftp;
        if (_railServers is not null) _railServers.Background = onServers ? ElioColors.Selection : ElioColors.Transparent;
        if (_railSftp is not null) _railSftp.Background = onSftp ? ElioColors.Selection : ElioColors.Transparent;
    }

    private async Task ShowSidebarSftpForAsync(HostEntry? host, bool interactive)
    {
        if (_sidebarSftpTitle is null || _sidebarSftpBody is null) return;

        if (host is null || host.Kind != HostKind.Ssh)
        {
            _sidebarFilesHostId = null;
            _sidebarSftpTitle.Text = L.T("SFTP files");
            _sidebarSftpBody.Content = SftpPlaceholder();
            return;
        }

        _sidebarSftpTitle.Text = $"SFTP · {host.Name}";
        if (_sidebarFiles.TryGetValue(host.Id, out FilesView? existing))
        {
            _sidebarFilesHostId = host.Id;
            _sidebarSftpBody.Content = existing;
            return;
        }

        _sidebarFilesHostId = host.Id;
        FilesView? created = await Workspace.CreateSidebarFilesAsync(host, interactive);
        if (created is null)
        {
            if (_sidebarFilesHostId == host.Id) _sidebarSftpBody.Content = SftpPlaceholder();
            return;
        }

        _sidebarFiles[host.Id] = created;
        if (_sidebarFilesHostId == host.Id) _sidebarSftpBody.Content = created;
    }

    /// <summary>
    /// Shows or hides the left sidebar, so that a terminal can have the whole width of the window. The choice is
    /// kept: a window opens the way it was left.
    /// </summary>
    public void ToggleSidebar()
    {
        // A phone slides its list over the terminal instead, with a button of its own.
        if (_wide is null) return;

        AppServices.Settings.SidebarVisible = !AppServices.Settings.SidebarVisible;
        ApplySidebarVisibility();
        AppServices.SaveSettings();
        Workspace.FocusActive();
    }

    // Closes the server list if it is open, and says whether it was. Only a phone has one that closes.
    private Func<bool>? _closeDrawer;

    // Android's back closes what lies on top, and with nothing open it puts the app away. Left to the system it would
    // end the app, and with it every open connection.
    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (Dialogs.Cancel() || _closeDrawer?.Invoke() == true)
        {
            e.Handled = true;
        }
        else if (AppServices.LeaveApp is { } leave)
        {
            e.Handled = true;
            leave();
        }
    }

    // One thing at a time: the terminal fills the screen and the server list slides over it from a button.
    private Grid PhoneLayout()
    {
        HostList.HorizontalAlignment = HorizontalAlignment.Left;
        HostList.Width = PhoneDrawerWidth;
        HostList.IsVisible = true;

        // The list's own fill is a tint meant to lie on the window's backdrop. Over the terminal it needs something solid under it.
        HostList.Background = ElioColors.Window;

        var scrim = new Border { Background = ElioColors.Scrim, IsVisible = true };
        Button toggle = ElioStyle.IconButton(ElioStyle.Icon(ElioStyle.IconMenu, ElioColors.Text), null, 30);
        toggle.Width = 34;
        // Level with the tabs, in the middle of the bar they sit in.
        toggle.Margin = new Thickness(6, 9, 0, 0);
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.VerticalAlignment = VerticalAlignment.Top;
        toggle.Focusable = false;
        toggle.Tag = "drawer-toggle";

        void Show(bool open) => HostList.IsVisible = scrim.IsVisible = open;

        _closeDrawer = () =>
        {
            if (!HostList.IsVisible) return false;
            Show(false);
            return true;
        };

        toggle.Click += (_, _) => Show(!HostList.IsVisible);
        scrim.PointerPressed += (_, _) => Show(false);
        HostList.ConnectRequested += _ => Show(false);
        HostList.FilesRequested += _ => Show(false);
        HostList.OpenManyRequested += _ => Show(false);
        HostList.Localtonet.ConnectRequested += _ => Show(false);
        HostList.Localtonet.FilesRequested += _ => Show(false);
        HostList.FilesWithAnotherRequested += _ => Show(false);
        HostList.Localtonet.FilesWithAnotherRequested += _ => Show(false);

        return new Grid { Children = { Workspace, toggle, scrim, HostList } };
    }

    // On a phone the keyboard covers the bottom of the screen. Everything moves up out of its way, so the
    // key row ends up resting on top of the keyboard. The system's own bars are already allowed for.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!AppServices.MobileLayout || TopLevel.GetTopLevel(this) is not { } top) return;

        // The window can be up before the platform has said how the app is put away, so that is asked for on the press.
        top.BackRequested -= OnBackRequested;
        top.BackRequested += OnBackRequested;
        if (top.InputPane is not { } keyboard) return;

        // Android takes the keyboard away from an app that is left and does not say so on the way back, which left its
        // room empty. So the keyboard is let go of on the way out, and a tap brings it back.
        Action putAway = () =>
        {
            top.FocusManager?.Focus(null);
            Root.Margin = default;
        };
        AppServices.WentToBackground += putAway;
        DetachedFromVisualTree += (_, _) => AppServices.WentToBackground -= putAway;

        // What changes while Android has the app out of sight, such as the account's devices arriving while the browser is
        // in front, comes back drawn wrong. Everything is measured and drawn again on the way back.
        Action drawAgain = () => Dispatcher.UIThread.Post(() =>
        {
            foreach (Layoutable part in this.GetVisualDescendants().OfType<Layoutable>().ToList())
            {
                part.InvalidateMeasure();
                part.InvalidateArrange();
                part.InvalidateVisual();
            }
        }, DispatcherPriority.Background);
        AppServices.CameToForeground += drawAgain;
        DetachedFromVisualTree += (_, _) => AppServices.CameToForeground -= drawAgain;

        // The room is given back by what the keyboard says it has become, not by the rectangle it last
        // covered: an iPhone goes on reporting that rectangle after the keyboard has gone, and the app stayed
        // squeezed into the top half of the screen.
        keyboard.StateChanged += (_, e) =>
        {
            double covered = e.NewState == Avalonia.Controls.Platform.InputPaneState.Open ? e.EndRect.Height : 0;

            // Never more than the keyboard can really take, whatever is reported.
            Root.Margin = new Thickness(0, 0, 0, Math.Clamp(covered, 0, Bounds.Height * 0.7));
        };
    }

    /// <summary>Brings back the tabs from last time, if the user wants that.</summary>
    public void RestoreSession()
    {
        if (AppServices.Settings.RestoreSessions) Workspace.Restore(AppServices.LoadLayout(), HostList.Find);
    }

    private void Run(string action)
    {
        switch (action)
        {
            case "palette": _ = ShowPaletteAsync(); break;
            case "new-tab": _ = ShowHostPickerAsync(); break;
            case "local-shell": OpenLocalShell(); break;
            case "add-server": _ = HostList.AddAsync(); break;
            case "import-ssh": ShowImportResult(L.T("OpenSSH import"), HostList.ImportSshConfig); break;
            case "settings": _ = ShowSettingsAsync(); break;
            case "sync": _ = ShowSyncAsync(); break;
            case "keychain": _ = ShowKeychainAsync(); break;
            case "shortcuts": _ = ShowShortcutsAsync(); break;
            case "workspaces": _ = ShowWorkspacesAsync(); break;
            case "toggle-sidebar": ToggleSidebar(); break;
            case "toggle-files":
                if (_wide is not null) SelectSidebar(SidebarMode.Sftp);
                else _ = Workspace.ToggleFilesBesideAsync();
                break;
            case "font-larger": ChangeFontSize(AppServices.Settings.FontSize + 1); break;
            case "font-smaller": ChangeFontSize(AppServices.Settings.FontSize - 1); break;
            case "font-reset": ChangeFontSize(DefaultFontSize); break;
        }
    }

    private static void ChangeFontSize(double size)
    {
        AppServices.Settings.FontSize = Math.Clamp(size, 8, 32);
        AppServices.SaveSettings();
    }

    /// <summary>Lets the user run one command on many servers, with these already ticked.</summary>
    public Task RunOnManyAsync(IReadOnlyList<HostEntry> preselected, string? command) =>
        Dialogs.RunOnHostsAsync(HostList.Hosts.Where(IsSsh).ToList(), preselected.Where(IsSsh).ToList(), command, Workspace.RunOnHostAsync);

    /// <summary>Types a snippet into the terminal in front, after asking for its blanks if it has any.</summary>
    public async Task RunSnippetAsync(Snippet snippet)
    {
        if (await FillBlanksAsync(snippet.Name, snippet.Command) is string command) Workspace.TypeInActive(command);
    }

    // A snippet sent to many servers has its blanks filled once, for all of them.
    private async Task RunOnManyFilledAsync(IReadOnlyList<HostEntry> hosts, string? command)
    {
        string? filled = command;
        if (command is not null && (filled = await FillBlanksAsync(L.T("Run a command on several servers"), command)) is null) return;
        await RunOnManyAsync(hosts, filled);
    }

    /// <summary>The command with its blanks filled in, or null if the user backed out. A command without blanks comes back as it is.</summary>
    private async Task<string?> FillBlanksAsync(string title, string command)
    {
        IReadOnlyList<SnippetBlank> blanks = SnippetTemplate.Blanks(command);
        if (blanks.Count == 0) return command;
        return await Dialogs.FillBlanksAsync(title, blanks) is { } values ? SnippetTemplate.Fill(command, values) : null;
    }

    /// <summary>
    /// Shows a proxy command before it runs for the first time on this device, and remembers a yes for that command,
    /// word for word. A server entry can come from sync or from a file, and this is a program started on this computer.
    /// </summary>
    private async Task<bool> ApproveProxyCommandAsync(string command, CancellationToken cancellation)
    {
        Vault vault = AppServices.Vault;
        string name = Elio.Connections.ProxyCommand.ApprovalName(command);
        if (vault.IsAvailable && vault.GetLocal(name) is not null) return true;

        bool yes = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Dialogs.ConfirmAsync(
            L.T("Run a command to connect?"),
            L.T("This server connects through a command that runs on this computer, with your rights:\n\n{0}\n\nRun it? Elio remembers the answer for this command.", command),
            L.T("Run it")));
        cancellation.ThrowIfCancellationRequested();
        if (yes && vault.IsAvailable) vault.SetLocal(name, DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return yes;
    }

    // Running a command without a shell is something only SSH offers.
    private static bool IsSsh(HostEntry host) => host.Kind == HostKind.Ssh;

    private void ShowImportResult(string title, Func<string> import)
    {
        string note;
        try
        {
            note = import();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            note = ErrorText.Of(ex);
        }

        _ = Dialogs.ShowMessageAsync(title, note);
    }

    public async Task ShowSettingsAsync()
    {
        if (await Dialogs.EditSettingsAsync(AppServices.Settings)) AppServices.SaveSettings();
    }

    /// <summary>Opens this computer's usual shell in a new tab.</summary>
    public void OpenLocalShell()
    {
        if (AppServices.LocalShells.Count > 0) _ = Workspace.OpenAsync(AppServices.LocalShells[0]);
    }

    private IEnumerable<PaletteItem> HostItems() =>
        HostList.Hosts.Select(h => new PaletteItem(h.Name, HostListView.Describe(h), () => _ = Workspace.OpenAsync(h)))
            .Concat(AppServices.Settings.SimpleInterface
                ? Enumerable.Empty<PaletteItem>()
                : AppServices.Localtonet.Devices.Select(d => new PaletteItem(d.Name, L.T("Localtonet device"), () => _ = Workspace.OpenAsync(d))))
            .Concat(AppServices.LocalShells.Select(s => new PaletteItem(s.Name, L.T("Local shell"), () => _ = Workspace.OpenAsync(s))));

    /// <summary>
    /// What a simple window leaves out: the parts that want an account, a second window, or a workspace to be
    /// understood before they are any use. They are all in the palette again once the setting is turned off.
    /// </summary>
    private static bool NotForASimpleWindow(PaletteItem item) =>
        item.Detail == "Localtonet"
        || item.Detail == L.T("Workspaces")
        || item.Title == L.T("Sync")
        || item.Title == L.T("Commands run by AI tools")
        || item.Title == L.T("Watch a shared terminal")
        || item.Title == L.T("Share this terminal / stop")
        || item.Title == L.T("Share and let others type / stop");

    /// <summary>Asks which other server to put beside this one, and opens the files of both to copy between them.</summary>
    public async Task OpenFilesWithAnotherAsync(HostEntry? host)
    {
        if (host is null) return;

        if (!IsSsh(host))
        {
            await Dialogs.ShowMessageAsync(L.T("Files"), L.T("The file panel only opens for SSH servers."));
            return;
        }

        // The same server may be picked again: that is two folders of one machine side by side.
        HostEntry? other = null;
        List<PaletteItem> items = HostList.Hosts.Where(IsSsh).Select(h => new PaletteItem(h.Name, HostListView.Describe(h), () => other = h))
            .Concat(AppServices.Localtonet.Devices.Where(IsSsh).Select(d => new PaletteItem(d.Name, L.T("Localtonet device"), () => other = d)))
            .ToList();

        if (await Dialogs.ChooseAsync(items, L.T("Server to copy files to and from")) is not PaletteItem chosen) return;
        chosen.Run();
        if (other is not null) await Workspace.OpenFilesBetweenAsync(host, other);
    }

    public Task ShowSyncAsync() => Dialogs.ShowSyncAsync(AppServices.Sync, () => HostList.Localtonet.SignInAsync(offerSync: false));

    private async Task ShowHostPickerAsync()
    {
        if (await Dialogs.ChooseAsync(HostItems().ToList(), L.T("Server to connect to")) is PaletteItem item) item.Run();
    }

    /// <summary>Lists the containers Docker is running here and opens a shell in the chosen one.</summary>
    public async Task ShowDockerAsync()
    {
        List<HostEntry> containers;
        try
        {
            containers = await Elio.Connections.DockerContainers.ListAsync(CancellationToken.None);
        }
        catch (IOException ex)
        {
            await Dialogs.ShowMessageAsync("Docker", ErrorText.Of(ex));
            return;
        }

        if (containers.Count == 0)
        {
            await Dialogs.ShowMessageAsync("Docker", L.T("No containers are running."));
            return;
        }

        var items = containers.Select(c => new PaletteItem(c.Name, string.Join("  \u00b7  ", c.Tags), () => _ = Workspace.OpenAsync(c))).ToList();
        if (await Dialogs.ChooseAsync(items, L.T("Container to open a shell in")) is PaletteItem chosen) chosen.Run();
    }

    /// <summary>Lists the pods running in the cluster kubectl points at, and opens a shell in the chosen one.</summary>
    public async Task ShowKubernetesAsync()
    {
        List<HostEntry> pods;
        try
        {
            pods = await Elio.Connections.KubernetesPods.ListAsync(CancellationToken.None);
        }
        catch (IOException ex)
        {
            await Dialogs.ShowMessageAsync("Kubernetes", ErrorText.Of(ex));
            return;
        }

        if (pods.Count == 0)
        {
            await Dialogs.ShowMessageAsync("Kubernetes", L.T("No pods are running."));
            return;
        }

        var items = pods.Select(p => new PaletteItem(p.Name, string.Join("  \u00b7  ", p.Tags), () => _ = Workspace.OpenAsync(p))).ToList();
        if (await Dialogs.ChooseAsync(items, L.T("Pod to open a shell in")) is PaletteItem chosen) chosen.Run();
    }

    /// <summary>The commands that can have a shortcut, under the names the user knows them by.</summary>
    private static List<(string Action, string Name)> ShortcutActions() =>
    [
        ("palette", L.T("Command palette")),
        ("new-tab", L.T("Connect to a server")),
        ("local-shell", L.T("Open local shell")),
        ("split-right", L.T("Split right")),
        ("split-down", L.T("Split down")),
        ("close-pane", L.T("Close pane")),
        ("next-tab", L.T("Next tab")),
        ("previous-tab", L.T("Previous tab")),
        ("broadcast", L.T("Turn broadcast input on / off")),
        ("find", L.T("Find in output")),
        ("reopen-tab", L.T("Reopen closed tab")),
        ("last-tab", L.T("Last used tab")),
        ("zoom-pane", L.T("Zoom pane in / out")),
        ("clear", L.T("Clear screen and history")),
        ("group-tabs", L.T("Group tabs by repository")),
        ("previous-prompt", L.T("Go to the previous command")),
        ("next-prompt", L.T("Go to the next command")),
        ("copy-output", L.T("Copy the last command's output")),
        ("picture", L.T("Take a picture of this terminal")),
        ("history", L.T("Command history")),
        ("toggle-sidebar", L.T("Show or hide the server list")),
        ("toggle-files", L.T("Show or hide the server's files")),
        ("font-larger", L.T("Larger text")),
        ("font-smaller", L.T("Smaller text")),
        ("font-reset", L.T("Reset text size")),
        ("settings", L.T("Settings")),
        ("shortcuts", L.T("Keyboard shortcuts")),
    ];

    public async Task ShowShortcutsAsync()
    {
        if (await Dialogs.EditShortcutsAsync(AppServices.Settings, ShortcutActions())) AppServices.SaveSettings();
    }

    public async Task ShowPaletteAsync()
    {
        var items = new List<PaletteItem>
        {
            new(L.T("Split right"), L.T("Pane"), () => Workspace.SplitActive(Orientation.Horizontal)),
            new(L.T("Split down"), L.T("Pane"), () => Workspace.SplitActive(Orientation.Vertical)),
            new(L.T("Close pane"), L.T("Pane"), () => _ = Workspace.CloseActivePaneAsync()),
            new(L.T("Add server"), L.T("Servers"), () => _ = HostList.AddAsync()),
            new(L.T("Add group"), L.T("Servers"), () => _ = HostList.AddGroupAsync(null)),
            new(L.T("Open selected side by side"), L.T("Servers"), () => _ = Workspace.OpenGridAsync(HostList.SelectedHosts)),
            new(L.T("Run a command on several servers"), L.T("Servers"), () => _ = RunOnManyAsync(HostList.SelectedHosts, null)),
            new(L.T("Import servers…"), ImportSources, () => _ = ShowImportAsync()),
            new(L.T("Export servers to a file"), L.T("Servers"), () => _ = ExportServersAsync()),
            new(L.T("Export servers as an OpenSSH config file"), "~/.ssh/config", () => _ = ExportSshConfigAsync()),
            new(L.T("Save this layout as a workspace…"), L.T("Workspaces"), () => _ = SaveWorkspaceAsync()),
            new(L.T("Open workspace…"), L.T("Workspaces"), () => _ = ChooseWorkspaceToOpenAsync()),
            new(L.T("Rename workspace…"), L.T("Workspaces"), () => _ = RenameWorkspaceAsync()),
            new(L.T("Delete workspace…"), L.T("Workspaces"), () => _ = DeleteWorkspaceAsync()),
            new(L.T("Show or hide the server's files"), L.T("Pane"), () => _ = Workspace.ToggleFilesBesideAsync()),
            new(L.T("Show or hide the server list"), L.T("App"), ToggleSidebar),
            new(L.T("Open files beside"), L.T("Pane"), () => _ = Workspace.OpenFilesBesideAsync()),
            new(L.T("Open files with another server…"), L.T("Pane"), () => _ = OpenFilesWithAnotherAsync(Workspace.ActiveHost)),
            new(L.T("Turn broadcast input on / off"), L.T("Pane"), Workspace.ToggleBroadcast),
            new(L.T("Save output / stop"), L.T("Pane"), Workspace.ToggleOutputLog),
            new(L.T("Record this terminal (asciinema) / stop"), L.T("Pane"), Workspace.ToggleRecording),
            new(L.T("Find in output"), L.T("Pane"), Workspace.FindInActive),
            new(L.T("Compare folders"), L.T("Pane"), Workspace.CompareFilesInActive),
            new(L.T("Synchronise folders…"), L.T("Pane"), Workspace.SynchroniseFilesInActive),
            new(L.T("Zoom pane in / out"), L.T("Pane"), Workspace.ToggleZoom),
            new(L.T("Clear screen and history"), L.T("Pane"), Workspace.ClearActive),
            new(L.T("Reopen closed tab"), L.T("Pane"), Workspace.ReopenClosedTab),
            new(L.T("Last used tab"), L.T("Pane"), Workspace.SelectPreviousTab),
            new(L.T("Diagnose connection"), L.T("Pane"), () => _ = Workspace.DiagnoseActiveAsync()),
            new(L.T("Sync"), L.T("App"), () => _ = ShowSyncAsync()),
            new(L.T("Keychain"), L.T("App"), () => _ = ShowKeychainAsync()),
            new(L.T("Commands run by AI tools"), L.T("App"), Workspace.ShowAiPanel),
            AppServices.Localtonet.SignedIn
                ? new(L.T("Sign out of Localtonet"), "Localtonet", AppServices.Localtonet.SignOut)
                : new(L.T("Sign in with Localtonet"), "Localtonet", () => _ = HostList.Localtonet.SignInAsync()),
            new(L.T("Refresh Localtonet devices"), "Localtonet", () => _ = AppServices.Localtonet.RefreshAsync()),
            new(L.T("Get access keys for all devices…"), "Localtonet", () => _ = HostList.Localtonet.ImportKeysAsync()),
            new(L.T("Add another Localtonet account"), "Localtonet", () => _ = HostList.Localtonet.SignInAsync()),
            new(L.T("Docker containers"), L.T("Servers"), () => _ = ShowDockerAsync()),
            new(L.T("Kubernetes pods"), L.T("Servers"), () => _ = ShowKubernetesAsync()),
            new(L.T("Docker containers on a server…"), L.T("Servers"), () => _ = ShowRemoteDockerAsync(null)),
            new(L.T("Keyboard shortcuts"), L.T("App"), () => _ = ShowShortcutsAsync()),
            new(L.T("Settings"), L.T("App"), () => _ = ShowSettingsAsync()),
            new(L.T("Group tabs by repository"), L.T("Pane"), Workspace.GroupTabs),
            new(L.T("Share this terminal / stop"), L.T("Pane"), () => _ = Workspace.ShareActiveAsync(allowInput: false)),
            new(L.T("Share and let others type / stop"), L.T("Pane"), () => _ = Workspace.ShareActiveAsync(allowInput: true)),
            new(L.T("Watch a shared terminal"), L.T("App"), () => _ = Workspace.JoinSharedAsync()),
        };
        items.Add(new(L.T("Go to the previous command"), L.T("Pane"), () => Workspace.GoToPrompt(older: true)));
        items.Add(new(L.T("Go to the next command"), L.T("Pane"), () => Workspace.GoToPrompt(older: false)));
        items.Add(new(L.T("Copy the last command's output"), L.T("Pane"), () => _ = Workspace.CopyLastOutputAsync()));
        items.Add(new(L.T("Mark commands in this shell (bash, zsh, PowerShell)"), L.T("Pane"), Workspace.MarkCommandsInActive));
        items.Add(new(L.T("Take a picture of this terminal"), L.T("Pane"), Workspace.TakePictureOfActive));
        items.Add(new(L.T("Command history"), L.T("Pane"), () => _ = Workspace.ShowHistoryAsync()));
        if (!AppServices.MobileLayout) items.Add(new(L.T("Check for updates"), L.T("App"), () => _ = UpdateCheck.CheckNowAsync(Workspace)));
        items.AddRange(PluginItems());
        // Only the snippets for the server in front, and those for every terminal.
        HostEntry? inFront = Workspace.ActiveHost;
        items.AddRange(HostList.Snippets
            .Where(s => SnippetScope.AppliesTo(s, inFront, AppServices.Library))
            .Select(s => new PaletteItem(s.Name, s.Folder is { Length: > 0 } folder ? folder : L.T("Command"), () => _ = RunSnippetAsync(s))));
        items.AddRange(HostItems());

        if (AppServices.Settings.SimpleInterface) items.RemoveAll(NotForASimpleWindow);

        if (await Dialogs.ChooseAsync(items, L.T("Search for a command or server")) is PaletteItem chosen) chosen.Run();
    }
}

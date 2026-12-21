using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Elio.Connections;
using Elio.Core;
using Elio.Terminal;

namespace Elio.UI;

public sealed record SecretAnswer(string Secret, bool Remember);

public sealed record PaletteItem(string Title, string? Detail, Action Run);

/// <summary>
/// Shows one dialog at a time inside the window. Real windows don't exist on phones,
/// so this is the only dialog mechanism the app has.
/// </summary>
public sealed partial class DialogHost : Panel
{
    // Room for the halo a text box gets when it has the keyboard, which a scrolling area would otherwise cut
    // off at its edges. The scroller is pulled out by as much as its content is pushed in, so nothing moves.
    private static readonly Thickness ScrollInset = new(4, 4, 16, 4);
    private static readonly Thickness ScrollOutset = new(-4, -4, 0, -4);

    private readonly Queue<Func<Task>> _waiting = new();
    private bool _showing;
    private Action? _cancelCurrent;

    public Control? CurrentDialog { get; private set; }

    /// <summary>
    /// Takes the keyboard after a dialog when what had it before is gone, as a menu's entry is once the menu closes.
    /// </summary>
    public Action? KeyboardHome { get; set; }

    public DialogHost()
    {
        IsVisible = false;

        // Takes the keyboard for a dialog that has no box to give it to.
        Focusable = true;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || _cancelCurrent is null) return;
            _cancelCurrent();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => Fit();
    }

    /// <summary>Closes the dialog on screen the way Escape does. False if there was none.</summary>
    public bool Cancel()
    {
        if (_cancelCurrent is null) return false;
        _cancelCurrent();
        return true;
    }

    private const double EdgeGap = 8;
    private double _ownMaxWidth = double.PositiveInfinity;
    private double _ownMaxHeight = double.PositiveInfinity;

    // A dialog is as wide as it was made to be, unless the screen is narrower: a phone held upright has less
    // room than most dialogs ask for, and one that sticks out past both edges cannot be read or cancelled.
    private void Fit()
    {
        if (CurrentDialog is not { } dialog || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        dialog.MaxWidth = Math.Min(_ownMaxWidth, Math.Max(1, Bounds.Width - 2 * EdgeGap));
        dialog.MaxHeight = Math.Min(_ownMaxHeight, Math.Max(1, Bounds.Height - 2 * EdgeGap));
    }

    private Task<T> Enqueue<T>(T cancelled, Func<TaskCompletionSource<T>, Control> build)
    {
        var result = new TaskCompletionSource<T>();
        _waiting.Enqueue(async () =>
        {
            Control dialog = build(result);
            CurrentDialog = dialog;
            _cancelCurrent = () => result.TrySetResult(cancelled);

            // Shown before anything goes into it: nothing in a hidden panel can take the keyboard, and what was typed
            // for the dialog then went to the terminal behind it.
            IInputElement? before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            IsVisible = true;
            var scrim = new Border { Background = ElioColors.Scrim };
            scrim.PointerPressed += (_, e) =>
            {
                result.TrySetResult(cancelled);
                e.Handled = true;
            };
            Children.Add(scrim);
            _ownMaxWidth = dialog.MaxWidth;
            _ownMaxHeight = dialog.MaxHeight;
            Children.Add(WithCloseButton(dialog, () => result.TrySetResult(cancelled)));
            if (!IsKeyboardFocusWithin) Focus();
            Fit();

            // Whatever way the dialog ends, it comes down. One whose work failed used to stay up for good, over
            // everything, with no dialog able to follow it; the failure itself reaches whoever asked for the dialog.
            await ((Task)result.Task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            Children.Clear();
            CurrentDialog = null;
            _cancelCurrent = null;
            IsVisible = false;

            // The keyboard goes back where it was, unless whoever asked has already put it somewhere.
            IInputElement? now = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (now is null || ReferenceEquals(now, this) || now is Visual gone && TopLevel.GetTopLevel(gone) is null)
            {
                if (before is Control { IsEffectivelyVisible: true } back and not MenuItem && TopLevel.GetTopLevel(back) == TopLevel.GetTopLevel(this)) back.Focus();
                else KeyboardHome?.Invoke();
            }
        });
        _ = Pump();
        return result.Task;
    }

    /// <summary>
    /// Puts a small close button on the dialog's top corner. Closing that way is the same as cancelling, so every
    /// dialog has a way out that does not depend on finding the right button.
    /// </summary>
    private static Grid WithCloseButton(Control dialog, Action close)
    {
        // Drawn plainly, on a fill of its own: a faint mark in the corner was easy to miss.
        Button button = ElioStyle.IconButton(ElioStyle.Icon(ElioStyle.IconClose, ElioColors.Text, 16, 1.8), L.T("Close"), 30);
        button.Background = ElioColors.Control;
        button.HorizontalAlignment = HorizontalAlignment.Right;
        button.VerticalAlignment = VerticalAlignment.Top;
        button.Margin = new Thickness(0, 12, 12, 0);
        button.Tag = "dialog-close";
        button.Click += (_, _) => close();

        // The holder stands where the dialog stood, so the button follows the dialog's corner wherever that is.
        var holder = new Grid { HorizontalAlignment = dialog.HorizontalAlignment, VerticalAlignment = dialog.VerticalAlignment, Margin = dialog.Margin };
        dialog.Margin = default;
        holder.Children.Add(dialog);
        holder.Children.Add(button);
        return holder;
    }

    private async Task Pump()
    {
        if (_showing) return;
        _showing = true;
        while (_waiting.TryDequeue(out Func<Task>? next)) await next();
        _showing = false;
    }

    private static Button MakeButton(string text, bool primary, bool danger = false)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(16, 6),
            MinWidth = 76,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(ElioStyle.ControlRadius),
            Tag = primary || danger ? "primary" : "secondary",
        };

        // The class is what keeps the color while the pointer is over the button. Without it the theme's grey takes over.
        if (danger || primary)
        {
            button.Background = danger ? ElioColors.Danger : ElioColors.Accent;
            button.Foreground = ElioColors.AccentText;
            button.Classes.Add(danger ? "danger" : "primary");
        }

        return button;
    }

    private static Border Card(Control child, double width = 440) => new()
    {
        Background = ElioColors.Elevated,
        BorderBrush = ElioColors.Border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(ElioStyle.DialogRadius),
        BoxShadow = ElioStyle.DialogShadow,
        Padding = new Thickness(24, 22, 24, 20),
        Width = width,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Child = child,
    };

    private static Control Frame(string title, Control body, params Button[] buttons) => Frame(title, body, 440, buttons);

    private static Control Frame(string title, Control body, double width, params Button[] buttons)
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 16 };
        Control middle = body as ScrollViewer ?? Scrolling(body); // one that scrolls itself shrinks to the row without a second bar
        WrapPanel actions = Actions(buttons);
        Grid.SetRow(middle, 1);
        Grid.SetRow(actions, 2);
        layout.Children.Add(Title(title));
        layout.Children.Add(middle);
        layout.Children.Add(actions);
        return Card(layout, width);
    }

    // In a window too short for the whole dialog this part scrolls, so that the buttons under it stay in reach. The
    // room around it is for the focus rings, which a scroller would otherwise cut.
    private static ScrollViewer Scrolling(Control content) => new() { Margin = new Thickness(-4), Content = new Border { Padding = new Thickness(4), Child = content } };

    // The buttons at the foot of a dialog, against its right edge. On a screen too narrow for them in one
    // row they go on to a second one rather than off the side.
    private static WrapPanel Actions(params Button[] buttons)
    {
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        foreach (Button button in buttons) actions.Children.Add(button);
        return actions;
    }

    // Leaves room at the right for the close button every dialog carries in that corner.
    private static TextBlock Title(string text) => new() { Text = text, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = ElioColors.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 36, 0) };

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 12, Foreground = ElioColors.TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 0, 0, 5) };

    private static TextBlock Paragraph(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = ElioColors.Text, LineHeight = 19 };

    private static TextBox Input(string? value = null, bool secret = false, string? tag = null) => new()
    {
        Text = value,
        PasswordChar = secret ? '•' : default,
        Tag = tag,
    };

    private static TextBox MultiLine(string? value, string tag) => new()
    {
        Text = value,
        AcceptsReturn = true,
        MinHeight = 64,
        MaxHeight = 140,
        TextWrapping = TextWrapping.NoWrap,
        Tag = tag,
    };

    private static CheckBox Check(string text, bool value, string tag) => new() { Content = text, IsChecked = value, Foreground = ElioColors.Text, Tag = tag };

    /// <summary>
    /// A number in a range, shown as a slider with its value written beside it. Sliding applies the number as it
    /// moves, so what it does to the text can be seen behind the dialog; the dialog writes the file when it is saved.
    /// </summary>
    /// <param name="slider">Made by the caller, so that the dialog can ask it for its number later on.</param>
    private static Control Spinner(Slider slider, string label, double value, double min, double max, double step, string tag, Action<double> apply)
    {
        slider.Minimum = min;
        slider.Maximum = max;
        slider.TickFrequency = step;
        slider.IsSnapToTickEnabled = true;
        slider.Value = Math.Clamp(value, min, max);
        slider.Tag = tag;

        var number = new TextBlock
        {
            Text = slider.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture),
            FontSize = 12,
            Foreground = ElioColors.Text,
            Width = 40,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };

        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != Avalonia.Controls.Primitives.RangeBase.ValueProperty) return;
            number.Text = slider.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            apply(slider.Value);
        };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(slider);
        Grid.SetColumn(number, 1);
        row.Children.Add(number);
        return Field(label, row);
    }

    private static StackPanel Field(string label, Control input)
    {
        // A screen reader reads the box by the label written above it, which it cannot tell belongs to it.
        if (Avalonia.Automation.AutomationProperties.GetName(input) is null) Avalonia.Automation.AutomationProperties.SetName(input, label);
        return new() { Children = { Label(label), input } };
    }

    /// <summary>
    /// The box that lets AI tools run commands on one server is one of two switches, and the other one is in Settings.
    /// Ticked with that one off it would look allowed and do nothing, so the form says so and offers to turn the
    /// other on from here.
    /// </summary>
    /// <returns>The note to put under the box, and the box that asks for Settings to be switched on too.</returns>
    private static (Control Note, CheckBox Everywhere) McpSettingsNote(CheckBox mcpCommands) => SettingsNote(
        mcpCommands,
        L.T("This does nothing yet: running commands is switched off for all AI tools in Settings."),
        "mcp-everywhere",
        () => AppServices.Settings.McpRunCommands);

    /// <summary>The same for the box that lets AI tools send files to one server and save files from it.</summary>
    private static (Control Note, CheckBox Everywhere) McpFilesSettingsNote(CheckBox mcpFiles) => SettingsNote(
        mcpFiles,
        L.T("This does nothing yet: sending and receiving files is switched off for all AI tools in Settings."),
        "mcp-files-everywhere",
        () => AppServices.Settings.McpTransferFiles);

    private static (Control Note, CheckBox Everywhere) SettingsNote(CheckBox box, string message, string tag, Func<bool> switchedOn)
    {
        CheckBox everywhere = Check(L.T("Switch it on in Settings too"), false, tag);
        var note = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(26, 0, 0, 0),
            Children =
            {
                new TextBlock { Text = message, Foreground = ElioColors.Accent, TextWrapping = TextWrapping.Wrap, FontSize = 12 },
                everywhere,
            },
        };
        void Show() => note.IsVisible = box.IsChecked == true && !switchedOn();
        box.IsCheckedChanged += (_, _) => Show();
        Show();
        return (note, everywhere);
    }

    /// <summary>Asked for on the very form, with the reason in front of the user: the other half of the permission.</summary>
    private static void SwitchOnMcpInSettings(CheckBox mcpCommands, CheckBox everywhere)
    {
        if (mcpCommands.IsChecked != true || everywhere.IsChecked != true || AppServices.Settings.McpRunCommands) return;

        AppServices.Settings.McpRunCommands = true;
        AppServices.SaveSettings();
    }

    private static void SwitchOnMcpFilesInSettings(CheckBox mcpFiles, CheckBox everywhere)
    {
        if (mcpFiles.IsChecked != true || everywhere.IsChecked != true || AppServices.Settings.McpTransferFiles) return;

        AppServices.Settings.McpTransferFiles = true;
        AppServices.SaveSettings();
    }

    private static void SubmitOnEnter(Control input, Action submit) => input.KeyDown += (_, e) =>
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        submit();
    };

    private static void FocusWhenShown(Control input) => input.AttachedToVisualTree += (_, _) => input.Focus();

    /// <returns>What was entered, or null if cancelled.</returns>
    public Task<SecretAnswer?> AskSecretAsync(string title, string message, bool offerRemember) => Enqueue<SecretAnswer?>(null, result =>
    {
        TextBox input = Input(secret: true, tag: "secret");
        var remember = new CheckBox { Content = L.T("Store in the encrypted vault"), IsChecked = true, IsVisible = offerRemember, Foreground = ElioColors.Text, Tag = "remember" };
        Button ok = MakeButton(L.T("Connect"), primary: true);
        Button cancel = MakeButton(L.T("Cancel"), primary: false);
        void Submit() => result.TrySetResult(new SecretAnswer(input.Text ?? string.Empty, remember.IsChecked == true));
        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => result.TrySetResult(null);
        SubmitOnEnter(input, Submit);
        FocusWhenShown(input);
        return Frame(title, new StackPanel { Spacing = 10, Children = { Paragraph(message), input, remember } }, cancel, ok);
    });

    /// <returns>The text entered, or null if cancelled.</returns>
    public Task<string?> AskTextAsync(string title, string label, string? initial, string confirmText) => Enqueue<string?>(null, result =>
    {
        TextBox input = Input(initial, tag: "text");
        Button ok = MakeButton(confirmText, primary: true);
        Button cancel = MakeButton(L.T("Cancel"), primary: false);
        void Submit()
        {
            if (!string.IsNullOrWhiteSpace(input.Text)) result.TrySetResult(input.Text.Trim());
        }

        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => result.TrySetResult(null);
        SubmitOnEnter(input, Submit);
        FocusWhenShown(input);

        // What is there already is chosen, so typing replaces it.
        input.AttachedToVisualTree += (_, _) => input.SelectAll();
        return Frame(title, Field(label, input), cancel, ok);
    });

    /// <summary>
    /// Shows a picture that was just taken, with what one usually wants next: copy it again, open it, or see where it went.
    /// </summary>
    /// <param name="copy">Puts the picture on the clipboard.</param>
    /// <param name="open">Opens the saved file, or the folder it is in when asked for that.</param>
    public Task ShowPictureAsync(string title, Avalonia.Media.Imaging.Bitmap picture, string path, Func<Task> copy, Action<bool> open) => Enqueue(false, result =>
    {
        const double MaxWidth = 720, MaxHeight = 400, MinCardWidth = 440, Padding = 48;

        Button folder = MakeButton(L.T("Show in folder"), primary: false);
        Button file = MakeButton(L.T("Open"), primary: false);
        Button again = MakeButton(L.T("Copy"), primary: true);
        folder.Click += (_, _) => open(true);
        file.Click += (_, _) => open(false);
        again.Click += async (_, _) =>
        {
            await copy();
            result.TrySetResult(true);
        };

        // The picture is shown whole and never enlarged, and the window is made to fit it: a tall narrow terminal
        // gets a narrow window rather than a wide one with empty bands beside the picture.
        double scale = Math.Min(1, Math.Min(MaxWidth / Math.Max(1, picture.Size.Width), MaxHeight / Math.Max(1, picture.Size.Height)));
        double width = Math.Max(1, picture.Size.Width * scale);
        double height = Math.Max(1, picture.Size.Height * scale);

        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new Border
                {
                    Width = width,
                    Height = height,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    CornerRadius = new CornerRadius(ElioStyle.ControlRadius),
                    BoxShadow = ElioStyle.PopoverShadow,
                    ClipToBounds = true,
                    Child = new Image { Source = picture, Stretch = Stretch.Uniform, Tag = "picture" },
                },
                new TextBlock
                {
                    Text = L.T("Copied. Saved as {0}", System.IO.Path.GetFileName(path)),
                    FontSize = 12,
                    Foreground = ElioColors.TextMuted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center,
                },
            },
        };

        Control frame = Frame(title, body, folder, file, again);
        if (frame is Border card) card.Width = Math.Max(MinCardWidth, width + Padding);
        return frame;
    });

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, bool danger = false, string? cancelText = null) => Enqueue(false, result =>
    {
        Button ok = MakeButton(confirmText, primary: !danger, danger: danger);
        Button cancel = MakeButton(cancelText ?? L.T("Cancel"), primary: false);
        ok.Click += (_, _) => result.TrySetResult(true);
        cancel.Click += (_, _) => result.TrySetResult(false);
        return Frame(title, Paragraph(message), cancel, ok);
    });

    /// <summary>Asks which of a few ways to go on. The first is offered as the usual one.</summary>
    /// <returns>The place of the chosen one in the list, or -1 if cancelled.</returns>
    public Task<int> AskChoiceAsync(string title, string message, params string[] choices) => Enqueue(-1, result =>
    {
        // One under the other, since two long labels and Cancel do not fit side by side in every language.
        var body = new StackPanel { Spacing = 8, Children = { Paragraph(message) } };
        for (int i = 0; i < choices.Length; i++)
        {
            int choice = i;
            Button button = MakeButton(choices[i], primary: i == 0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Click += (_, _) => result.TrySetResult(choice);
            body.Children.Add(button);
        }

        Button cancel = MakeButton(L.T("Cancel"), primary: false);
        cancel.Click += (_, _) => result.TrySetResult(-1);
        return Frame(title, body, cancel);
    });

    /// <returns>The host as edited, or null if cancelled.</returns>
    public Task<HostEntry?> EditHostAsync(HostEntry? existing, IReadOnlyList<(Guid? Id, string Name)> groups, IReadOnlyList<HostEntry> allHosts) => Enqueue<HostEntry?>(null, result =>
    {
        TextBox name = Input(existing?.Name, tag: "name");
        TextBox address = Input(existing?.Address, tag: "address");
        // An empty port is "the usual one": 22, or what the server's group says. A server that had its own keeps it.
        TextBox port = Input(existing is { Port: > 0 } ? existing.Port.ToString() : null, tag: "port");
        TextBox user = Input(existing?.User, tag: "user");
        TextBox key = Input(existing?.KeyPath, tag: "key");

        // The keychain's identities, led by "none", which is also where an identity the group supplies is shown.
        HostLibrary library = AppServices.Library;
        List<Identity> identities = library.Identities.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var identity = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "identity" };
        int identityIndex = 1 + identities.FindIndex(i => i.Id == existing?.IdentityId);
        var proxy = new ProxyFields(existing?.Proxy, forServer: true, existing is not null && !AppServices.Vault.IsLocked && AppServices.Vault.Get(ProxySettings.SecretId(existing.Id)) is not null);
        TextBox tags = Input(existing is null ? null : string.Join(", ", existing.Tags), tag: "tags");
        var group = new ComboBox { ItemsSource = groups.Select(g => g.Name).ToList(), SelectedIndex = Math.Max(0, groups.ToList().FindIndex(g => g.Id == existing?.GroupId)), HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "group" };
        var error = new TextBlock { Foreground = ElioColors.Danger, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        Button save = MakeButton(L.T("Save"), primary: true);
        Button cancel = MakeButton(L.T("Cancel"), primary: false);

        var kind = new ComboBox { ItemsSource = new[] { "SSH", "Telnet", L.T("Serial port"), L.T("Local shell") }, SelectedIndex = (int)(existing?.Kind ?? HostKind.Ssh), HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "kind" };

        SerialSettings line = existing?.Serial ?? new SerialSettings();
        int[] dataBitChoices = [5, 6, 7, 8];
        ComboBox Choice(string[] items, int selected, string tag) => new() { ItemsSource = items, SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch, Tag = tag };
        TextBox baud = Input(line.BaudRate.ToString(), tag: "baud");
        TextBox folder = Input(existing?.Directory, tag: "folder");
        TextBox variables = MultiLine(existing is null ? null : string.Join('\n', existing.Environment.Select(v => $"{v.Key}={v.Value}")), "environment");
        var local = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Field(L.T("Starting folder (empty for your home folder)"), folder),
                Field(L.T("Environment variables (one per line: NAME=value)"), variables),
            },
        };
        ComboBox dataBits = Choice(["5", "6", "7", "8"], Math.Max(0, Array.IndexOf(dataBitChoices, line.DataBits)), "data-bits");
        ComboBox parity = Choice([L.T("None"), L.T("Odd"), L.T("Even")],(int)line.Parity, "parity");
        ComboBox stopBits = Choice(["1", "2"], line.StopBits == 2 ? 1 : 0, "stop-bits");
        ComboBox flow = Choice([L.T("None"), L.T("Hardware (RTS/CTS)"), L.T("Software (XON/XOFF)")],(int)line.Flow, "flow");
        ComboBox enter = Choice(["CR", "LF", "CR+LF"], (int)line.Enter, "enter");
        CheckBox lineFeeds = Check(L.T("Show incoming LF as CR+LF"),line.LfToCrLf, "lf-crlf");
        CheckBox hexDump = Check(L.T("Show incoming data as a hex dump"),line.HexDump, "hex-dump");

        var frameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        Control[] frameFields = [Field(L.T("Data bits"), dataBits), Field(L.T("Parity"), parity), Field(L.T("Stop bits"), stopBits)];
        for (int i = 0; i < frameFields.Length; i++)
        {
            Grid.SetColumn(frameFields[i], i * 2);
            frameRow.Children.Add(frameFields[i]);
        }

        var serial = new StackPanel
        {
            Spacing = 12,
            Children = { Field(L.T("Baud rate"), baud), frameRow, Field(L.T("Flow control"), flow), Field(L.T("Enter key sends"), enter), lineFeeds, hexDump },
        };

        // Compact single-line helpers so the whole Session settings dialog fits without scrolling, like MobaXterm.
        static void CompactBox(TextBox box)
        {
            box.FontSize = 12.5;
            box.MinHeight = 28;
            box.Padding = new Thickness(8, 3);
            box.VerticalContentAlignment = VerticalAlignment.Center;
        }
        static void CompactCombo(ComboBox combo)
        {
            combo.FontSize = 12.5;
            combo.MinHeight = 28;
            combo.Padding = new Thickness(8, 3);
        }
        static Grid InlineField(string text, Control control, out TextBlock labelControl)
        {
            labelControl = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = ElioColors.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            Grid.SetColumn(labelControl, 0);
            Grid.SetColumn(control, 1);
            row.Children.Add(labelControl);
            row.Children.Add(control);
            return row;
        }
        static Grid Inline(string text, Control control) => InlineField(text, control, out _);
        static CheckBox ShortCheck(string label, string tip, bool value, string tag)
        {
            CheckBox box = Check(label, value, tag);
            box.FontSize = 12;
            box.MinHeight = 22;
            ToolTip.SetTip(box, tip);
            return box;
        }

        foreach (TextBox b in new[] { name, address, port, user, key, tags, baud, folder }) CompactBox(b);
        foreach (ComboBox c in new[] { identity, group, dataBits, parity, stopBits, flow, enter }) CompactCombo(c);

        var agent = new InheritableCheck(L.T("SSH Agent"), existing?.UseAgent == true, "agent");
        agent.Box.FontSize = 12;
        agent.Box.MinHeight = 22;
        ToolTip.SetTip(agent.Box, L.T("Use the keys in the SSH agent"));
        CheckBox forwardAgent = ShortCheck(L.T("Agent forwarding"), L.T("Let the server use my SSH agent (agent forwarding)"), existing?.ForwardAgent == true, "forward-agent");
        CheckBox mcpCommands = ShortCheck(L.T("AI commands"), L.T("AI tools may run commands on this server"), existing?.AllowMcpCommands == true, "mcp-commands");

        (Control mcpNote, CheckBox mcpEverywhere) = McpSettingsNote(mcpCommands);
        CheckBox mcpFiles = ShortCheck(L.T("AI files"), L.T("AI tools may send and receive files on this server"), existing?.AllowMcpFiles == true, "mcp-files");
        (Control mcpFilesNote, CheckBox mcpFilesEverywhere) = McpFilesSettingsNote(mcpFiles);
        CheckBox forwardX11 = ShortCheck(L.T("X11 forwarding"), L.T("Show the server's graphical programs here (X11 forwarding)"), existing?.ForwardX11 == true, "forward-x11");
        var mosh = new InheritableCheck(L.T("Mosh"), existing?.UseMosh == true, "mosh");
        mosh.Box.FontSize = 12;
        mosh.Box.MinHeight = 22;
        ToolTip.SetTip(mosh.Box, L.T("Use Mosh, which survives sleep and changing networks (the server needs mosh-server)"));
        CheckBox reconnect = ShortCheck(L.T("Auto-reconnect"), L.T("Reconnect automatically if the connection drops"), existing?.AutoReconnect ?? true, "reconnect");
        CheckBox logOutput = ShortCheck(L.T("Save log"), L.T("Save the output of every session with this server to a file"), existing?.LogOutput == true, "log-output");
        CheckBox recordSessions = ShortCheck(L.T("Record session"), L.T("Record every session with this server (asciinema)"), existing?.RecordSessions == true, "record-sessions");
        CheckBox shareConnection = ShortCheck(L.T("Share connection"), L.T("Open more terminals to this server over the connection already open (no second login; not with X11 forwarding)"), existing?.ShareConnection == true, "share-connection");
        TextBox keepAlive = Input(existing is { KeepAliveSeconds: > 0 } ? existing.KeepAliveSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) : null, tag: "keep-alive");
        keepAlive.PlaceholderText = "20";
        CompactBox(keepAlive);
        string jumpNames = existing is null ? string.Empty : string.Join(", ", existing.JumpHosts.Select(id => allHosts.FirstOrDefault(h => h.Id == id)?.Name).OfType<string>());
        TextBox jumps = Input(jumpNames, tag: "jumps");
        CompactBox(jumps);
        TextBox forwards = MultiLine(existing is null ? null : string.Join('\n', existing.Forwards), "forwards");
        forwards.MinHeight = 52;
        forwards.MaxHeight = 84;
        forwards.FontSize = 12;
        TextBox script = MultiLine(existing?.LoginScript, "script");
        script.MinHeight = 46;
        script.MaxHeight = 68;
        script.FontSize = 12;
        TextBox remote = Input(existing?.RemoteCommand, tag: "remote");
        CompactBox(remote);

        // The same variables as a local profile's, asked of the server instead. They are kept in one place on the server entry.
        TextBox sshVariables = MultiLine(existing is null || existing.Kind != HostKind.Ssh ? null : string.Join('\n', existing.Environment.Select(v => $"{v.Key}={v.Value}")), "ssh-environment");
        sshVariables.MinHeight = 46;
        sshVariables.MaxHeight = 68;
        sshVariables.FontSize = 12;

        Control jumpsField = Inline(L.T("Jump hosts"), jumps);
        ToolTip.SetTip(jumps, L.T("Jump hosts (in order, by saved name, separated by commas)"));
        Control forwardsField = Field(L.T("Port forwards (one per line: L 8080:localhost:80, R 9000:localhost:3000, D 1080)"), forwards);
        Control remoteField = Inline(L.T("Remote command"), remote);
        ToolTip.SetTip(remote, L.T("Remote command (runs instead of the shell)"));
        Control keepAliveField = Inline(L.T("Keep-alive (s)"), keepAlive);
        Control scriptField = Field(L.T("Login script"), script);
        Control sshVarsField = Field(L.T("Environment variables (NAME=value)"), sshVariables);

        // Four-column compact checkbox grid (2 rows x 4 cols) like MobaXterm's Advanced SSH settings.
        var sshChecks = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*,8,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 4 };
        Control[] row0Checks = [forwardX11, agent.Box, forwardAgent, mosh.Box];
        Control[] row1Checks = [reconnect, shareConnection, logOutput, recordSessions];
        for (int i = 0; i < 4; i++)
        {
            Grid.SetRow(row0Checks[i], 0);
            Grid.SetColumn(row0Checks[i], i * 2);
            sshChecks.Children.Add(row0Checks[i]);

            Grid.SetRow(row1Checks[i], 1);
            Grid.SetColumn(row1Checks[i], i * 2);
            sshChecks.Children.Add(row1Checks[i]);
        }

        var mcpSection = new StackPanel
        {
            Spacing = 4,
            IsVisible = !AppServices.Settings.SimpleInterface,
            Children = { mcpCommands, mcpNote, mcpFiles, mcpFilesNote },
        };

        // Tab index: 0 = Advanced, 1 = Network (SSH only), 2 = Bookmark & Group.
        int activeTab = 0;
        Button MakeTabButton(string label) => new()
        {
            Content = label,
            Padding = new Thickness(10, 4),
            FontSize = 12,
            CornerRadius = new CornerRadius(ElioStyle.ControlRadius, ElioStyle.ControlRadius, 0, 0),
            BorderThickness = new Thickness(1, 1, 1, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
        };

        Button advancedTabButton = MakeTabButton(L.T("Advanced SSH settings"));
        Button networkTabButton = MakeTabButton(L.T("Network settings"));
        Button bookmarkTabButton = MakeTabButton(L.T("Bookmark settings"));
        Button[] tabButtons = [advancedTabButton, networkTabButton, bookmarkTabButton];

        Control identityField = Inline(L.T("Identity"), identity);
        Control keyField = Inline(L.T("Private key"), key);
        var authRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        Grid.SetColumn(identityField, 0);
        Grid.SetColumn(keyField, 2);
        authRow.Children.Add(identityField);
        authRow.Children.Add(keyField);

        var scriptsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        Grid.SetColumn(scriptField, 0);
        Grid.SetColumn(sshVarsField, 2);
        scriptsRow.Children.Add(scriptField);
        scriptsRow.Children.Add(sshVarsField);

        var advancedTabContent = new StackPanel
        {
            Spacing = 8,
            Children = { authRow, sshChecks, remoteField, scriptsRow, serial, local, mcpSection },
        };

        var jumpKeepRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,150") };
        Grid.SetColumn(jumpsField, 0);
        Grid.SetColumn(keepAliveField, 2);
        jumpKeepRow.Children.Add(jumpsField);
        jumpKeepRow.Children.Add(keepAliveField);

        var networkTabContent = new StackPanel
        {
            Spacing = 8,
            IsVisible = false,
            Children = { jumpKeepRow, proxy.View, forwardsField },
        };

        name.PlaceholderText = L.T("Same as address if left empty");
        var groupTagsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        Control groupField = Inline(L.T("Group"), group);
        Control tagsField = Inline(L.T("Tags"), tags);
        Grid.SetColumn(groupField, 0);
        Grid.SetColumn(tagsField, 2);
        groupTagsRow.Children.Add(groupField);
        groupTagsRow.Children.Add(tagsField);

        var bookmarkTabContent = new StackPanel
        {
            Spacing = 8,
            IsVisible = false,
            Children = { Inline(L.T("Name"), name), groupTagsRow },
        };

        Control[] tabPanels = [advancedTabContent, networkTabContent, bookmarkTabContent];

        void SelectTab(int index)
        {
            if (index == 1 && !networkTabButton.IsVisible) index = 0;
            activeTab = index;
            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool on = i == activeTab;
                tabPanels[i].IsVisible = on;
                tabButtons[i].Background = on ? ElioColors.Surface : ElioColors.Transparent;
                tabButtons[i].BorderBrush = on ? ElioColors.Border : ElioColors.Transparent;
                tabButtons[i].Foreground = on ? ElioColors.Text : ElioColors.TextMuted;
                tabButtons[i].FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
            }
        }

        for (int i = 0; i < tabButtons.Length; i++)
        {
            int idx = i;
            tabButtons[i].Click += (_, _) => SelectTab(idx);
        }

        void Fail(string message, bool inAdvanced, int targetTab = -1)
        {
            error.Text = message;
            error.IsVisible = true;
            if (targetTab >= 0) SelectTab(targetTab);
            else if (inAdvanced) SelectTab(1);

            Avalonia.Threading.Dispatcher.UIThread.Post(() => error.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
        }

        void Submit()
        {
            var chosen = (HostKind)kind.SelectedIndex;
            bool ssh = chosen == HostKind.Ssh;
            bool network = chosen is HostKind.Ssh or HostKind.Telnet;
            string host = address.Text?.Trim() ?? string.Empty;
            string account = user.Text?.Trim() ?? string.Empty;
            int number = 0;

            // A user name or a port left empty is fine where the identity or the group supplies one.
            ResolvedHost inherited = Inherited(withIdentity: true);
            bool portGiven = !string.IsNullOrWhiteSpace(port.Text);
            if (host.Length == 0 || (ssh && account.Length == 0 && inherited.User.Length == 0) || (network && portGiven && (!int.TryParse(port.Text, out number) || number is < 1 or > 65535)))
            {
                Fail(chosen switch
                {
                    HostKind.Ssh => L.T("An address, a user name and a valid port are required."),
                    HostKind.Telnet => L.T("An address and a valid port are required."),
                    HostKind.Serial => L.T("A port name is required."),
                    _ => L.T("A command to run is required."),
                }, inAdvanced: false);
                return;
            }

            // Zero is "the group's port", and is only saved where a group really has one to give. Everywhere
            // else the usual port is written out, as it always was.
            if (network && !portGiven) number = !ssh ? 23 : inherited.PortFrom is null ? ConnectionResolver.DefaultSshPort : 0;

            ProxySettings? through = null;
            if (ssh && !proxy.TryRead(out through, out string proxyProblem))
            {
                Fail(proxyProblem, inAdvanced: true);
                return;
            }

            SerialSettings? serialSettings = null;
            if (chosen == HostKind.Serial)
            {
                if (!int.TryParse(baud.Text, out int speed) || speed < 1)
                {
                    Fail(L.T("The baud rate must be a positive number."),inAdvanced: false);
                    return;
                }

                serialSettings = new SerialSettings
                {
                    BaudRate = speed,
                    DataBits = dataBitChoices[Math.Max(0, dataBits.SelectedIndex)],
                    Parity = (SerialParity)Math.Max(0, parity.SelectedIndex),
                    StopBits = stopBits.SelectedIndex == 1 ? 2 : 1,
                    Flow = (SerialFlow)Math.Max(0, flow.SelectedIndex),
                    Enter = (SerialEnter)Math.Max(0, enter.SelectedIndex),
                    LfToCrLf = lineFeeds.IsChecked == true,
                    HexDump = hexDump.IsChecked == true,
                };
            }

            var environment = new Dictionary<string, string>();
            string variableText = chosen switch
            {
                HostKind.Local => variables.Text ?? string.Empty,
                HostKind.Ssh => sshVariables.Text ?? string.Empty,
                _ => string.Empty,
            };
            foreach (string variable in variableText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = variable.IndexOf('=');
                if (equals < 1)
                {
                    Fail(L.T("This is not a variable: {0}", variable), inAdvanced: chosen == HostKind.Ssh);
                    return;
                }

                environment[variable[..equals].Trim()] = variable[(equals + 1)..];
            }

            var jumpIds = new List<Guid>();
            foreach (string jumpName in ssh ? (jumps.Text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [])
            {
                HostEntry? hop = allHosts.FirstOrDefault(h => h.Id != existing?.Id && h.Name.Equals(jumpName, StringComparison.CurrentCultureIgnoreCase));
                if (hop is null)
                {
                    Fail(L.T("Jump host not found: {0}", jumpName),inAdvanced: true);
                    return;
                }

                jumpIds.Add(hop.Id);
            }

            var parsedForwards = new List<PortForward>();
            foreach (string forwardLine in ssh ? (forwards.Text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [])
            {
                if (PortForward.TryParse(forwardLine) is not PortForward forward)
                {
                    Fail(L.T("Could not read the port forward: {0}", forwardLine),inAdvanced: true);
                    return;
                }

                parsedForwards.Add(forward);
            }

            if (ssh) SwitchOnMcpInSettings(mcpCommands, mcpEverywhere);
            if (ssh) SwitchOnMcpFilesInSettings(mcpFiles, mcpFilesEverywhere);

            var entry = new HostEntry
            {
                Id = existing?.Id ?? Guid.NewGuid(),
                Kind = chosen,
                Name = string.IsNullOrWhiteSpace(name.Text) ? host : name.Text.Trim(),
                Address = host,
                Port = network ? number : 0,
                User = ssh ? account : string.Empty,
                KeyPath = !ssh || string.IsNullOrWhiteSpace(key.Text) ? null : key.Text.Trim(),
                IdentityId = ssh && identity.SelectedIndex > 0 ? identities[identity.SelectedIndex - 1].Id : null,
                GroupId = group.SelectedIndex >= 0 ? groups[group.SelectedIndex].Id : null,
                Tags = (tags.Text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(),
                UseAgent = ssh && agent.Own,
                ForwardAgent = ssh && forwardAgent.IsChecked == true,
                AllowMcpCommands = ssh && mcpCommands.IsChecked == true,
                AllowMcpFiles = ssh && mcpFiles.IsChecked == true,
                ForwardX11 = ssh && forwardX11.IsChecked == true,
                UseMosh = ssh && mosh.Own,
                Proxy = through,

                // A shell that was closed has nothing to come back to.
                AutoReconnect = chosen != HostKind.Local && reconnect.IsChecked == true,
                JumpHosts = jumpIds,
                Forwards = parsedForwards,
                LoginScript = string.IsNullOrWhiteSpace(script.Text) ? null : script.Text.Trim(),
                RemoteCommand = !ssh || string.IsNullOrWhiteSpace(remote.Text) ? null : remote.Text.Trim(),
                Serial = serialSettings,
                Directory = chosen != HostKind.Local || string.IsNullOrWhiteSpace(folder.Text) ? null : folder.Text.Trim(),
                Environment = environment,
                LogOutput = logOutput.IsChecked == true,
                RecordSessions = recordSessions.IsChecked == true,
                ShareConnection = ssh && shareConnection.IsChecked == true,
                KeepAliveSeconds = ssh && int.TryParse(keepAlive.Text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int seconds) ? Math.Clamp(seconds, 0, 3600) : 0,
            };
            proxy.Store(entry.Id, through);
            result.TrySetResult(entry);
        }

        save.Click += (_, _) => Submit();
        cancel.Click += (_, _) => result.TrySetResult(null);
        foreach (TextBox box in new[] { name, address, port, user, key, tags, jumps, remote, baud }) SubmitOnEnter(box, Submit);
        FocusWhenShown(address);

        // Top protocol icon strip (MobaXterm Session settings style).
        (HostKind Kind, string Label, string Icon)[] protocols =
        [
            (HostKind.Ssh, "SSH", ElioStyle.IconTerminal),
            (HostKind.Telnet, "Telnet", ElioStyle.IconDevices),
            (HostKind.Serial, L.T("Serial port"), ElioStyle.IconLines),
            (HostKind.Local, L.T("Local shell"), ElioStyle.IconPanes),
        ];
        var protocolBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var protocolButtons = new List<Button>(protocols.Length);
        for (int i = 0; i < protocols.Length; i++)
        {
            int idx = i;
            var (_, labelText, iconPath) = protocols[i];
            var btn = new Button
            {
                Width = 74,
                Padding = new Thickness(6, 5),
                CornerRadius = new CornerRadius(ElioStyle.ControlRadius),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new StackPanel
                {
                    Spacing = 3,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        ElioStyle.Icon(iconPath, ElioColors.Text, 16, 1.6),
                        new TextBlock { Text = labelText, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center },
                    },
                },
            };
            btn.Click += (_, _) => kind.SelectedIndex = idx;
            protocolButtons.Add(btn);
            protocolBar.Children.Add(btn);
        }

        // Basic settings row: inline Remote host | Username | Port (single compact 28px row like MobaXterm).
        var basicHeader = new TextBlock { Text = L.T("Basic SSH settings"), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = ElioColors.TextMuted, Margin = new Thickness(0, 0, 0, 6) };
        var basicRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,0.68*,10,104") };
        Grid addressField = InlineField(L.T("Address"), address, out TextBlock addressLabel);
        Control userField = Inline(L.T("User name"), user);
        Control portField = Inline(L.T("Port"), port);
        Grid.SetColumn(addressField, 0);
        Grid.SetColumn(userField, 2);
        Grid.SetColumn(portField, 4);
        basicRow.Children.Add(addressField);
        basicRow.Children.Add(userField);
        basicRow.Children.Add(portField);

        var basicBox = new Border
        {
            Background = ElioColors.Surface,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(ElioStyle.ControlRadius),
            Padding = new Thickness(10, 8),
            Child = new StackPanel { Children = { basicHeader, basicRow } },
        };

        // What an SSH server with these choices would connect with if it said nothing itself: with the identity
        // picked here, or without it, which is what the first entry of the identity list has to show.
        ResolvedHost Inherited(bool withIdentity) => ConnectionResolver.Resolve(
            new HostEntry
            {
                Id = existing?.Id ?? Guid.Empty,
                Kind = HostKind.Ssh,
                Port = 0,
                GroupId = group.SelectedIndex >= 0 ? groups[group.SelectedIndex].Id : null,
                IdentityId = withIdentity && identity.SelectedIndex > 0 ? identities[identity.SelectedIndex - 1].Id : null,

                // A key file of the server's own keeps the group's identity out, and with it that identity's user name.
                KeyPath = withIdentity && !string.IsNullOrWhiteSpace(key.Text) ? key.Text.Trim() : null,
            },
            library);

        // Shows, in the fields a server may leave empty, what then applies and which group it comes from.
        bool showingInherited = false;
        void ShowInherited()
        {
            if (showingInherited) return;
            showingInherited = true;

            ResolvedHost fromGroup = Inherited(withIdentity: false);
            int chosenIdentity = identity.ItemsSource is null ? identityIndex : Math.Max(0, identity.SelectedIndex);
            identity.ItemsSource = identities.Select(i => i.Name)
                .Prepend(fromGroup.Identity is null ? L.T("None (enter below)") : FromGroup(fromGroup.Identity.Name, fromGroup.IdentityFrom))
                .ToList();
            identity.SelectedIndex = chosenIdentity;

            ResolvedHost applies = Inherited(withIdentity: true);
            bool ssh = (HostKind)kind.SelectedIndex == HostKind.Ssh;
            bool own = identity.SelectedIndex > 0;

            // An identity stands in for the key file and the password, and for the user name when it has one.
            userField.IsVisible = ssh && !(own && identities[identity.SelectedIndex - 1].User.Length > 0);
            keyField.IsVisible = ssh && !own;
            Grid.SetColumnSpan(addressField, ssh ? (userField.IsVisible ? 1 : 3) : ((HostKind)kind.SelectedIndex == HostKind.Telnet ? 3 : 5));
            user.PlaceholderText = applies.User.Length == 0 ? null : FromGroup(applies.User, applies.UserFrom);
            port.PlaceholderText = ssh ? FromGroup(applies.Port.ToString(), applies.PortFrom) : "23";
            jumps.PlaceholderText = applies.JumpHosts.Count == 0 ? null : FromGroup(JumpHostNames(applies.JumpHosts, allHosts), applies.JumpHostsFrom);
            agent.ShowInherited(fromGroup.AgentFrom);
            mosh.ShowInherited(fromGroup.MoshFrom);
            proxy.SetInherited(fromGroup.Proxy is { } inheritedProxy
                ? FromGroup(inheritedProxy.Kind switch
                {
                    ProxyKind.Command => inheritedProxy.Command ?? string.Empty,
                    ProxyKind.Http => $"HTTP CONNECT {inheritedProxy.Host}:{inheritedProxy.Port}",
                    _ => $"SOCKS5 {inheritedProxy.Host}:{inheritedProxy.Port}",
                }, fromGroup.ProxyFrom)
                : null);

            showingInherited = false;
        }

        group.SelectionChanged += (_, _) => ShowInherited();
        identity.SelectionChanged += (_, _) => ShowInherited();
        agent.Box.IsCheckedChanged += (_, _) => ShowInherited();
        mosh.Box.IsCheckedChanged += (_, _) => ShowInherited();

        // Shows the fields that mean something for the chosen kind of connection.
        void ShowKind()
        {
            var chosen = (HostKind)kind.SelectedIndex;
            bool ssh = chosen == HostKind.Ssh;
            bool network = chosen is HostKind.Ssh or HostKind.Telnet;

            for (int i = 0; i < protocolButtons.Count; i++)
            {
                bool on = i == kind.SelectedIndex;
                protocolButtons[i].Background = on ? ElioColors.Selection : ElioColors.Surface;
                protocolButtons[i].BorderBrush = on ? ElioColors.Accent : ElioColors.Border;
            }

            basicHeader.Text = chosen switch
            {
                HostKind.Ssh => L.T("Basic SSH settings"),
                HostKind.Telnet => L.T("Basic Telnet settings"),
                HostKind.Serial => L.T("Basic Serial settings"),
                _ => L.T("Basic Shell settings"),
            };
            advancedTabButton.Content = chosen switch
            {
                HostKind.Ssh => L.T("Advanced SSH settings"),
                HostKind.Telnet => L.T("Advanced Telnet settings"),
                HostKind.Serial => L.T("Serial settings"),
                _ => L.T("Shell settings"),
            };

            IReadOnlyList<string> ports = chosen == HostKind.Serial ? SerialTransport.PortNames() : [];
            addressLabel.Text = chosen switch
            {
                HostKind.Serial => L.T("Port"),
                HostKind.Local => L.T("Command"),
                _ => L.T("Address"),
            };
            address.PlaceholderText = chosen switch
            {
                HostKind.Serial => ports.Count == 0 ? "COM3 / /dev/ttyUSB0" : string.Join(", ", ports),
                HostKind.Local => "bash --login -i",
                _ => null,
            };
            portField.IsVisible = network;
            authRow.IsVisible = ssh;
            identityField.IsVisible = ssh;
            serial.IsVisible = chosen == HostKind.Serial;
            local.IsVisible = chosen == HostKind.Local;
            sshChecks.IsVisible = ssh || chosen == HostKind.Telnet || chosen == HostKind.Local;
            agent.Box.IsVisible = forwardAgent.IsVisible = forwardX11.IsVisible = mosh.Box.IsVisible = shareConnection.IsVisible = ssh;
            remoteField.IsVisible = ssh;
            scriptsRow.IsVisible = ssh || chosen == HostKind.Telnet;
            sshVarsField.IsVisible = ssh;
            Grid.SetColumnSpan(scriptField, ssh ? 1 : 3);
            mcpSection.IsVisible = ssh && !AppServices.Settings.SimpleInterface;
            networkTabButton.IsVisible = ssh;
            reconnect.IsVisible = chosen != HostKind.Local;

            // Follows the kind only while the port is still the other kind's usual one.
            if (chosen == HostKind.Telnet && port.Text == "22") port.Text = "23";
            else if (ssh && port.Text == "23") port.Text = "22";

            // The user name and key fields are shown or hidden there, by the kind and by the identity together.
            ShowInherited();
            SelectTab(activeTab);
        }

        kind.SelectionChanged += (_, _) => ShowKind();
        kind.IsVisible = false;
        ShowKind();

        var tabStrip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { advancedTabButton, networkTabButton, bookmarkTabButton },
        };
        var tabBody = new Border
        {
            Background = ElioColors.Surface,
            BorderBrush = ElioColors.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0, ElioStyle.ControlRadius, ElioStyle.ControlRadius, ElioStyle.ControlRadius),
            Padding = new Thickness(10, 9),
            Child = new Panel { Children = { advancedTabContent, networkTabContent, bookmarkTabContent } },
        };

        return Frame(
            existing is null ? L.T("Session settings") : L.T("Edit server"),
            new ScrollViewer
            {
                MaxHeight = 520,
                Margin = ScrollOutset,
                Content = new StackPanel
                {
                    Margin = ScrollInset,
                    Spacing = 8,
                    Children =
                    {
                        kind,
                        protocolBar,
                        basicBox,
                        new StackPanel { Children = { tabStrip, tabBody } },
                        error,
                    },
                },
            },
            width: 680,
            cancel,
            save);
    });

    /// <summary>Lets the user change the settings in place. Returns true if they were saved.</summary>
    public async Task<bool> EditSettingsAsync(AppSettings settings)
    {
        // What the sliders change shows in the terminals at once, so it can be judged by looking rather than by
        // saving and opening the dialog again. A dialog that is not saved has to leave it as it was.
        double sizeBefore = settings.FontSize;
        double lineBefore = settings.TerminalLineSpacing;
        double letterBefore = settings.TerminalLetterSpacing;
        double scaleXBefore = settings.TerminalFontScaleX;
        bool boldBefore = settings.BoldAsFont;
        bool crispBefore = settings.TerminalCrispPixels;
        bool gdiBefore = settings.UseWin32Gdi;

        bool saved = await Enqueue(false, result => BuildSettingsDialog(settings, result));
        if (saved) return true;

        settings.FontSize = sizeBefore;
        settings.TerminalLineSpacing = lineBefore;
        settings.TerminalLetterSpacing = letterBefore;
        settings.TerminalFontScaleX = scaleXBefore;
        settings.BoldAsFont = boldBefore;
        settings.TerminalCrispPixels = crispBefore;
        settings.UseWin32Gdi = gdiBefore;
        AppServices.PreviewSettings();
        return false;
    }

    private Control BuildSettingsDialog(AppSettings settings, TaskCompletionSource<bool> result)
    {
        var themes = TerminalTheme.All.Select(t => t.Name).ToList();
        var theme = new ComboBox { ItemsSource = themes, SelectedIndex = Math.Max(0, themes.IndexOf(settings.Theme)), HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "theme" };

        // The first choice follows the operating system. Each language is listed under its own name.
        var languageNames = new List<string> { L.T("Same as the system") };
        languageNames.AddRange(L.Languages.Select(l => l.Name));
        int currentLanguage = settings.Language is null ? 0 : 1 + Math.Max(0, L.Languages.ToList().FindIndex(l => l.Code == settings.Language));
        var language = new ComboBox { ItemsSource = languageNames, SelectedIndex = currentLanguage, HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "language" };
        // What the text is drawn with, and the three numbers that decide how it is laid out. Each shows at once.
        Slider sizeSlider = new();
        Slider lineSlider = new();
        Slider letterSlider = new();
        Slider scaleXSlider = new();

        // The two fonts the app brings, then the monospaced ones this computer has.
        var fontNames = Elio.UI.Terminal.TerminalFonts.Monospaced().ToList();
        var font = new ComboBox
        {
            ItemsSource = fontNames,
            SelectedIndex = Math.Max(0, fontNames.FindIndex(one => string.Equals(one, settings.TerminalFont, StringComparison.OrdinalIgnoreCase))),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Tag = "terminal-font",
        };

        // The numbers as they are moved, before anything is written to the file.
        void Preview()
        {
            settings.TerminalFont = fontNames[Math.Max(0, font.SelectedIndex)];
            settings.FontSize = Math.Clamp(Math.Round(sizeSlider.Value, 1), 8, 32);
            settings.TerminalLineSpacing = Math.Round(lineSlider.Value, 1);
            settings.TerminalLetterSpacing = Math.Round(letterSlider.Value, 1);
            settings.TerminalFontScaleX = Math.Clamp(Math.Round(scaleXSlider.Value, 2), 0.8, 1.3);
            AppServices.PreviewSettings();
        }

        font.SelectionChanged += (_, _) => Preview();

        Control sizeRow = Spinner(sizeSlider, L.T("Font size"), settings.FontSize, 8, 32, 1, "size", _ => Preview());
        Control lineRow = Spinner(lineSlider, L.T("Line spacing"), settings.TerminalLineSpacing, -4, 12, 0.5, "line-spacing", _ => Preview());
        Control letterRow = Spinner(letterSlider, L.T("Letter spacing"), settings.TerminalLetterSpacing, -2, 4, 0.5, "letter-spacing", _ => Preview());
        Control scaleXRow = Spinner(scaleXSlider, L.T("Font width scale"), settings.TerminalFontScaleX <= 0 ? 1.0 : settings.TerminalFontScaleX, 0.8, 1.3, 0.05, "font-scale-x", _ => Preview());

        CheckBox paneStatus = Check(L.T("Show the line under the terminal: server and size"), settings.ShowPaneStatus, "pane-status");
        CheckBox ligatures = Check(L.T("Use font ligatures"), settings.Ligatures, "ligatures");
        CheckBox boldAsFont = Check(L.T("Use bold font for bold text"), settings.BoldAsFont, "bold-as-font");
        boldAsFont.IsCheckedChanged += (_, _) =>
        {
            settings.BoldAsFont = boldAsFont.IsChecked == true;
            AppServices.PreviewSettings();
        };
        CheckBox crispPixels = Check(L.T("Crisp pixel rendering (disable font antialiasing)"), settings.TerminalCrispPixels, "crisp-pixels");
        crispPixels.IsCheckedChanged += (_, _) =>
        {
            settings.TerminalCrispPixels = crispPixels.IsChecked == true;
            AppServices.PreviewSettings();
        };
        CheckBox useGdi = Check(L.T("Use Windows GDI text rendering"), settings.UseWin32Gdi, "use-gdi");
        useGdi.IsVisible = OperatingSystem.IsWindows();
        useGdi.IsCheckedChanged += (_, _) =>
        {
            settings.UseWin32Gdi = useGdi.IsChecked == true;
            AppServices.PreviewSettings();
        };
        Button resetDisplay = MakeButton(L.T("Reset display defaults"), primary: false);
        resetDisplay.Tag = "reset-display";
        resetDisplay.Click += (_, _) =>
        {
            var defaults = new AppSettings();
            int defaultFontIndex = fontNames.FindIndex(one => string.Equals(one, defaults.TerminalFont, StringComparison.OrdinalIgnoreCase));
            font.SelectedIndex = Math.Max(0, defaultFontIndex);
            sizeSlider.Value = defaults.FontSize;
            lineSlider.Value = defaults.TerminalLineSpacing;
            letterSlider.Value = defaults.TerminalLetterSpacing;
            scaleXSlider.Value = defaults.TerminalFontScaleX;
            ligatures.IsChecked = defaults.Ligatures;
            boldAsFont.IsChecked = defaults.BoldAsFont;
            crispPixels.IsChecked = defaults.TerminalCrispPixels;
            useGdi.IsChecked = defaults.UseWin32Gdi;
            Preview();
        };
        CheckBox restore = Check(L.T("Restore tabs at startup"), settings.RestoreSessions, "restore");
        CheckBox copy = Check(L.T("Copy on select"), settings.CopyOnSelect, "copy");
        CheckBox filesBeside = Check(L.T("Open a server's files beside it as soon as it connects (they open when asked for otherwise)"), settings.OpenFilesWithSsh, "files-beside");
        CheckBox remoteOnly = Check(L.T("Show a server's files on their own, without this computer's"), settings.FilesRemoteOnly, "files-remote-only");
        CheckBox paste = Check(L.T("Paste with right click"), settings.RightClickPaste, "paste");
        CheckBox light = Check(L.T("Light interface (applies after a restart)"), settings.LightInterface, "light");
        CheckBox simple = Check(L.T("Simple window: servers and terminals only (applies after a restart)"), settings.SimpleInterface, "simple");
        CheckBox followSystem = Check(L.T("Switch theme when the system goes light or dark"), settings.FollowSystemTheme, "follow-system");
        var lightTheme = new ComboBox { ItemsSource = themes, SelectedIndex = Math.Max(0, themes.IndexOf(settings.LightTheme)), HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "light-theme" };
        CheckBox groupTabs = Check(L.T("Keep tabs of the same repository together"), settings.GroupTabsByRepository, "group-tabs");
        TextBox shareServer = Input(settings.ShareServer, tag: "share-server");
        shareServer.PlaceholderText = AppServices.Sync.RelayServer.ToString();
        CheckBox keepShells = Check(L.T("Keep local shells running when Elio closes, and pick them up again"), settings.KeepShellsRunning, "keep-shells");
        CheckBox suggestions = Check(L.T("Suggest commands typed before while typing (Right arrow accepts, Alt with Up or Down chooses)"), settings.SuggestCommands, "suggestions");
        CheckBox seedSuggestions = Check(L.T("Start suggestions from the shell's own history file"), settings.SeedSuggestionsFromShellHistory, "seed-suggestions");
        CheckBox highlightCommands = Check(L.T("Color the command while it is typed"), settings.HighlightCommands, "highlight-commands");
        CheckBox highlightUnknown = Check(L.T("Show commands that cannot be found in red (aliases and functions are not known, and show red too)"), settings.HighlightUnknownCommands, "highlight-unknown");
        TextBox editor = Input(settings.EditorCommand, tag: "editor");
        editor.PlaceholderText = L.T("A program's path or name, such as {0} or {1}", "code", @"C:\Program Files\Notepad++\notepad++.exe");

        // A phone gets its versions from the store, so nothing is asked there and there is nothing to turn off.
        CheckBox updates = Check(L.T("Check for new versions when Elio starts"), settings.CheckForUpdates, "updates");
        updates.IsVisible = !AppServices.MobileLayout;
        Vault vault = AppServices.Vault;
        bool helloOffered = OperatingSystem.IsWindows() && vault.HelloSupported && (vault.HelloEnabled || WindowsHelloProtector.IsAvailable());
        CheckBox hello = Check(L.T("Ask for Windows Hello before saved passwords are used"), helloOffered && vault.HelloEnabled, "hello");
        hello.IsVisible = helloOffered;

        // Only where the device can check who is holding it. The setting is not written here: it changes only
        // after that check has succeeded, which happens once the dialog is out of its way.
        CheckBox lockApp = Check(L.T("Lock Elio with this device's fingerprint, face or passcode"), settings.LockApp, "lock-app");
        lockApp.IsVisible = AppServices.Authenticate is not null;
        CheckBox mcp = Check(L.T("Let AI tools connected with \"elio --mcp\" run commands on your servers"), settings.McpRunCommands, "mcp");
        CheckBox mcpFiles = Check(L.T("Let AI tools connected with \"elio --mcp\" send files from this computer to your servers and save files from them here"), settings.McpTransferFiles, "mcp-files");
        CheckBox mcpHttp = Check(L.T("Let AI tools that run elsewhere, such as Claude on the web, reach Elio over HTTP while it is open"), settings.McpHttpEnabled, "mcp-http");
        TextBox mcpPort = Input(settings.McpHttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture), tag: "mcp-http-port");
        CheckBox mcpNetwork = Check(L.T("Take connections from other devices on the network too, not only from this one"), settings.McpHttpAllInterfaces, "mcp-http-network");
        Control mcpHttpDetails = McpHttpDetails(mcpHttp, mcpPort, mcpNetwork);

        // Asked of the operating system each time, since another program may have taken the links over since.
        ILinkRegistration? links = AppServices.Links;
        bool linksWereOurs = links?.IsRegistered == true;
        CheckBox openLinks = Check(L.T("Open ssh:// and elio:// links with Elio"), linksWereOurs, "open-links");
        openLinks.IsVisible = links is not null;
        TextBox summon = Input(settings.SummonKey, tag: "summon");
        CheckBox fromTop = Check(L.T("Drop the window down from the top of the screen"), settings.SummonFromTop, "summon-top");
        TextBox highlights = MultiLine(string.Join('\n', settings.Highlights.Select(FormatHighlight)), "highlights");

        // The syntax definitions other clients ship: the words that say how a line went, a shell's own words, and so on.
        var syntaxNames = HighlightSyntax.All.Select(one => L.T(one.Name)).ToList();
        var syntax = new ComboBox
        {
            ItemsSource = syntaxNames,
            SelectedIndex = Math.Max(0, HighlightSyntax.All.ToList().FindIndex(one => one.Id == settings.HighlightSyntax)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Tag = "syntax-highlighting",
        };
        Button presets = MakeButton(L.T("Add the common rules"), primary: false);
        presets.Tag = "highlight-presets";
        presets.Click += (_, _) =>
        {
            var written = (highlights.Text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(ParseHighlight).ToList();
            var lines = written.Select(FormatHighlight).ToList();
            foreach (HighlightRule rule in HighlightPresets.Create())
                if (!written.Any(existing => string.Equals(existing.Pattern, rule.Pattern, StringComparison.Ordinal))) lines.Add(FormatHighlight(rule));
            highlights.Text = string.Join('\n', lines);
        };
        syntax.SelectionChanged += (_, _) =>
        {
            settings.HighlightSyntax = HighlightSyntax.All[Math.Max(0, syntax.SelectedIndex)].Id;
            Preview();
        };

        TextBox triggers = MultiLine(string.Join('\n', settings.Triggers), "triggers");
        Button save = MakeButton(L.T("Save"), primary: true);
        Button cancel = MakeButton(L.T("Cancel"), primary: false);

        save.Click += (_, _) =>
        {
            settings.Theme = themes[Math.Max(0, theme.SelectedIndex)];
            settings.Language = language.SelectedIndex <= 0 ? null : L.Languages[language.SelectedIndex - 1].Code;
            settings.FontSize = Math.Clamp(Math.Round(sizeSlider.Value, 1), 8, 32);
            settings.TerminalLineSpacing = Math.Round(lineSlider.Value, 1);
            settings.TerminalLetterSpacing = Math.Round(letterSlider.Value, 1);
            settings.TerminalFontScaleX = Math.Clamp(Math.Round(scaleXSlider.Value, 2), 0.8, 1.3);
            settings.ShowPaneStatus = paneStatus.IsChecked == true;
            settings.Ligatures = ligatures.IsChecked == true;
            settings.BoldAsFont = boldAsFont.IsChecked == true;
            settings.TerminalCrispPixels = crispPixels.IsChecked == true;
            settings.UseWin32Gdi = useGdi.IsChecked == true;
            settings.RestoreSessions = restore.IsChecked == true;
            settings.CopyOnSelect = copy.IsChecked == true;
            settings.OpenFilesWithSsh = filesBeside.IsChecked == true;
            settings.FilesRemoteOnly = remoteOnly.IsChecked == true;
            settings.RightClickPaste = paste.IsChecked == true;
            settings.LightInterface = light.IsChecked == true;
            settings.SimpleInterface = simple.IsChecked == true;
            settings.FollowSystemTheme = followSystem.IsChecked == true;
            settings.LightTheme = themes[Math.Max(0, lightTheme.SelectedIndex)];
            settings.SummonKey = string.IsNullOrWhiteSpace(summon.Text) ? null : summon.Text.Trim();
            settings.SummonFromTop = fromTop.IsChecked == true;
            settings.McpRunCommands = mcp.IsChecked == true;
            settings.McpTransferFiles = mcpFiles.IsChecked == true;
            settings.McpHttpEnabled = mcpHttp.IsChecked == true;
            settings.McpHttpPort = McpHttpHost.ParsePort(mcpPort.Text) ?? settings.McpHttpPort;
            settings.McpHttpAllInterfaces = mcpNetwork.IsChecked == true;
            settings.GroupTabsByRepository = groupTabs.IsChecked == true;
            settings.ShareServer = string.IsNullOrWhiteSpace(shareServer.Text) ? null : shareServer.Text.Trim();
            settings.KeepShellsRunning = keepShells.IsChecked == true;
            settings.SuggestCommands = suggestions.IsChecked == true;
            settings.SeedSuggestionsFromShellHistory = seedSuggestions.IsChecked == true;
            settings.HighlightCommands = highlightCommands.IsChecked == true;
            settings.HighlightUnknownCommands = highlightUnknown.IsChecked == true;
            settings.EditorCommand = (editor.Text ?? string.Empty).Trim();
            settings.CheckForUpdates = updates.IsChecked == true;
            if (helloOffered && (hello.IsChecked == true) != vault.HelloEnabled) _ = ChangeHelloAsync(vault, hello.IsChecked == true);
            if (lockApp.IsVisible && (lockApp.IsChecked == true) != settings.LockApp) _ = ChangeLockAsync(lockApp.IsChecked == true);
            if (links is not null && (openLinks.IsChecked == true) != linksWereOurs) _ = ChangeLinksAsync(links, openLinks.IsChecked == true);
            settings.HighlightSyntax = HighlightSyntax.All[Math.Max(0, syntax.SelectedIndex)].Id;
            settings.Highlights = (highlights.Text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(ParseHighlight).ToList();
            settings.Triggers = (triggers.Text ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
            result.TrySetResult(true);
        };
        cancel.Click += (_, _) => result.TrySetResult(false);

        return Frame(L.T("Settings"), new ScrollViewer { MaxHeight = 520, Margin = ScrollOutset, Content = new StackPanel { Margin = ScrollInset, Spacing = 12, Children = { new TextBlock { Text = L.T("Elio {0}", UpdateCheck.RunningText), FontSize = 12, Foreground = ElioColors.TextMuted, Tag = "version" }, Field(L.T("Language (applies after a restart)"), language), Field(L.T("Theme"), theme), followSystem, Field(L.T("Theme while the system is light"), lightTheme), Field(L.T("Terminal font"), font), sizeRow, lineRow, letterRow, scaleXRow, paneStatus, light, simple, ligatures, boldAsFont, crispPixels, useGdi, restore, updates, copy, paste, filesBeside, remoteOnly, groupTabs, keepShells, suggestions, seedSuggestions, highlightCommands, highlightUnknown, hello, lockApp, openLinks, Field(L.T("Editor for remote files (empty for the system's)"), editor), Field(L.T("Server that passes shared terminals along (empty uses the sync server)"), shareServer), Field(L.T("Key that shows or hides the window from anywhere (for example Ctrl+Oem3, applies after a restart)"), summon), fromTop, mcp, mcpFiles, mcpHttp, mcpHttpDetails, Field(L.T("Syntax highlighting"), syntax), Field(L.T("Text to highlight as well (one per line: #ff5555 error, or #ff5555/#330000 for a background)"), highlights), presets, Field(L.T("Tell me when the output shows (one word or regular expression per line, for new terminals; \"pattern => text\" types the text and Enter instead)"), triggers) } } }, resetDisplay, cancel, save);
    }

    /// <summary>
    /// What goes with the switch for AI tools over HTTP, shown while it is ticked: the port, whether other devices may
    /// connect, and the address to give the tool, with its secret, a way to copy it and a way to replace the secret.
    /// </summary>
    private Control McpHttpDetails(CheckBox enabled, TextBox port, CheckBox network)
    {
        var address = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, Tag = "mcp-http-address" };
        Avalonia.Automation.AutomationProperties.SetName(address, L.T("Address for the AI tool"));
        var problem = new TextBlock { Foreground = ElioColors.Danger, TextWrapping = TextWrapping.Wrap, FontSize = 12, Tag = "mcp-http-problem" };
        Button copy = MakeButton(L.T("Copy"), primary: false);
        Button renew = MakeButton(L.T("New secret"), primary: false);
        ToolTip.SetTip(renew, L.T("Makes a new secret. The old address stops working at once."));

        void Show()
        {
            // The secret is made as soon as the box is ticked, so the address can be copied before Settings is saved.
            string? secret = McpHttpHost.Secret(create: enabled.IsChecked == true);
            int chosen = McpHttpHost.ParsePort(port.Text) ?? AppServices.Settings.McpHttpPort;
            address.Text = secret is null ? string.Empty : McpHttpHost.Address(chosen, secret);
            problem.Text = McpHttpHost.Problem ?? string.Empty;
            problem.IsVisible = McpHttpHost.Problem is not null;
        }

        copy.Click += async (_, _) =>
        {
            if (string.IsNullOrEmpty(address.Text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(address.Text);
            copy.Content = "✓";
            await Task.Delay(1200);
            copy.Content = L.T("Copy");
        };
        renew.Click += (_, _) =>
        {
            McpHttpHost.RenewSecret();
            Show();
        };

        var details = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(26, 0, 0, 0),
            Children =
            {
                Field(L.T("Port"), port),
                network,
                Field(L.T("Address for the AI tool (keep it secret: whoever has it can do what the two switches above allow)"), address),
                new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8, Children = { copy, renew } },
                problem,
                new TextBlock
                {
                    Text = L.T("To reach it from outside this device, publish the port with a tunnel such as Localtonet, and give the AI tool the tunnel's https address followed by {0}/ and the secret.", McpHttpServer.Path),
                    Foreground = ElioColors.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12,
                },
            },
        };

        void Toggle()
        {
            details.IsVisible = enabled.IsChecked == true;
            Show();
        }

        enabled.IsCheckedChanged += (_, _) => Toggle();
        port.TextChanged += (_, _) => Show();
        Toggle();
        return details;
    }

    // Windows shows its own prompt, and waits for it, so this stays off the thread the window lives on.
    private async Task ChangeHelloAsync(Vault vault, bool enable)
    {
        try
        {
            await Task.Run(() =>
            {
                if (enable) vault.EnableHello();
                else vault.DisableHello();
            });
        }
        catch (VaultLockedException ex) when (ex.Reason == VaultLockReason.Cancelled)
        {
            // The user changed their mind, and the vault is as it was.
        }
        catch (VaultLockedException ex)
        {
            await ConfirmAsync("Windows Hello", ErrorText.Of(ex), L.T("Close"));
        }
    }

    private async Task ChangeLinksAsync(ILinkRegistration links, bool on)
    {
        try
        {
            if (on) links.Register();
            else links.Unregister();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            await ConfirmAsync(L.T("Settings"), ErrorText.Of(ex), L.T("Close"));
        }
    }

    // The device shows its own prompt. Refused or cancelled, the lock stays as it was, and the user is told so:
    // the box they ticked would otherwise seem to have been saved.
    private async Task ChangeLockAsync(bool on)
    {
        if (!await AppServices.Lock.SetOnAsync(on))
            await ConfirmAsync(L.T("Settings"), L.T("The device could not confirm that it is you, so the lock was left as it was."), L.T("Close"));
    }

    /// <summary>Lets the user change which keys run which command. Returns true if they were saved.</summary>
    /// <param name="actions">Each command's internal name and the name to show for it.</param>
    public Task<bool> EditShortcutsAsync(AppSettings settings, IReadOnlyList<(string Action, string Name)> actions) => Enqueue(false, result =>
    {
        var current = new ShortcutMap(settings.Shortcuts);
        var boxes = new Dictionary<string, TextBox>();
        var rows = new StackPanel { Spacing = 8 };
        foreach (var (action, name) in actions)
        {
            if (!ShortcutMap.Defaults.ContainsKey(action)) continue;

            TextBox box = Input(current.KeysFor(action), tag: "shortcut-" + action);
            boxes[action] = box;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,190") };
            Grid.SetColumn(box, 2);
            row.Children.Add(new TextBlock { Text = name, Foreground = ElioColors.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(box);
            rows.Children.Add(row);
        }

        var error = new TextBlock { Foreground = ElioColors.Danger, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        Button save = MakeButton(L.T("Save"), primary: true);
        Button cancel = MakeButton(L.T("Cancel"), primary: false);
        Button reset = MakeButton(L.T("Restore defaults"), primary: false);
        reset.Tag = "shortcuts-reset";
        reset.Click += (_, _) =>
        {
            foreach (var (action, box) in boxes) box.Text = ShortcutMap.Defaults[action];
        };

        save.Click += (_, _) =>
        {
            var changed = new Dictionary<string, string>();
            foreach (var (action, name) in actions)
            {
                if (!boxes.TryGetValue(action, out TextBox? box)) continue;

                string keys = string.Join(' ', (box.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (!ShortcutMap.IsValid(keys))
                {
                    error.Text = L.T("The keys for \"{0}\" could not be read: {1}", name, keys);
                    error.IsVisible = true;
                    return;
                }

                // Only what differs from the usual keys is kept, so later changes to the usual ones still arrive.
                if (new ShortcutMap(new Dictionary<string, string> { [action] = keys }).KeysFor(action) != new ShortcutMap(new Dictionary<string, string>()).KeysFor(action))
                    changed[action] = keys;
            }

            settings.Shortcuts = changed;
            result.TrySetResult(true);
        };
        cancel.Click += (_, _) => result.TrySetResult(false);

        return Frame(
            L.T("Keyboard shortcuts"),
            new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    Paragraph(L.T("Write keys like Ctrl+Shift+P. For a sequence of presses, put a space between them: Ctrl+K Ctrl+S.")),
                    new ScrollViewer { MaxHeight = 380, Margin = ScrollOutset, Content = new StackPanel { Margin = ScrollInset, Children = { rows } } },
                    error,
                },
            },
            reset,
            cancel,
            save);
    });

    private const uint DefaultHighlightColor = 0xE0AF68;

    /// <summary>
    /// A rule as it is written in Settings: the color the text is drawn in, then the color behind it when there is one
    /// after a slash, then the text or pattern. "#ff5555/#3a1111 \\berror\\b" marks errors in red on a dark red.
    /// </summary>
    private static string FormatHighlight(HighlightRule rule) =>
        rule.Background == 0 ? $"#{rule.Color:x6} {rule.Pattern}" : $"#{rule.Color:x6}/#{rule.Background:x6} {rule.Pattern}";

    private static HighlightRule ParseHighlight(string line)
    {
        line = line.Trim();
        int space = line.IndexOf(' ');
        if (!line.StartsWith('#') || space < 8) return new HighlightRule { Color = DefaultHighlightColor, Pattern = line };

        string[] colors = line[1..space].Split('/');
        if (!TryHighlightColor(colors[0], out uint color)) return new HighlightRule { Color = DefaultHighlightColor, Pattern = line };

        var rule = new HighlightRule { Color = color, Pattern = line[(space + 1)..].Trim() };
        if (rule.Pattern.Length == 0) return new HighlightRule { Color = DefaultHighlightColor, Pattern = line };
        if (colors.Length > 1 && TryHighlightColor(colors[1], out uint background)) rule.Background = background;
        return rule;
    }

    private static bool TryHighlightColor(string text, out uint color)
    {
        string digits = text.TrimStart('#');
        color = 0;
        return digits.Length == 6 && uint.TryParse(digits, System.Globalization.NumberStyles.HexNumber, null, out color);
    }

    /// <summary>A searchable list of commands. Returns the chosen one, or null if dismissed.</summary>
    public Task<PaletteItem?> ChooseAsync(IReadOnlyList<PaletteItem> items, string placeholder) => Enqueue<PaletteItem?>(null, result =>
    {
        const int MaxVisible = 12;
        const double RowHeight = 32;

        TextBox search = ElioStyle.SearchBox(placeholder);
        search.Tag = "search";
        search.MinHeight = 34;
        var list = new StackPanel { Spacing = 1 };
        List<PaletteItem> shown = [];
        int selected = 0;

        void Render()
        {
            list.Children.Clear();
            for (int i = 0; i < shown.Count; i++)
            {
                PaletteItem item = shown[i];
                var row = new Border
                {
                    Background = i == selected ? ElioColors.Selection : ElioColors.Transparent,
                    CornerRadius = new CornerRadius(ElioStyle.RowRadius),
                    Padding = new Thickness(10, 0),
                    Height = RowHeight,
                    Child = new DockPanel
                    {
                        Children =
                        {
                            DockRight(new TextBlock { Text = item.Detail, Foreground = ElioColors.TextMuted, FontSize = ElioStyle.SmallFontSize, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis }),
                            new TextBlock { Text = item.Title, Foreground = ElioColors.Text, FontSize = ElioStyle.BaseFontSize, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                        },
                    },
                };
                row.PointerPressed += (_, _) => result.TrySetResult(item);
                list.Children.Add(row);
            }
        }

        void Filter()
        {
            string text = search.Text?.Trim() ?? string.Empty;
            shown = items.Where(i => text.Length == 0 || HostListView.Mentions(i.Title, text) || (i.Detail is not null && HostListView.Mentions(i.Detail, text))).Take(MaxVisible).ToList();
            selected = 0;
            Render();
        }

        search.TextChanged += (_, _) => Filter();
        search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Down) selected = Math.Min(selected + 1, shown.Count - 1);
            else if (e.Key == Key.Up) selected = Math.Max(selected - 1, 0);
            else if (e.Key == Key.Enter)
            {
                if (shown.Count > 0) result.TrySetResult(shown[selected]);
                e.Handled = true;
                return;
            }
            else return;

            Render();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        Filter();
        FocusWhenShown(search);

        Border card = Card(new StackPanel { Spacing = 8, Children = { search, list } }, 580);
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new Thickness(0, 84, 0, 0);
        card.Padding = new Thickness(10);
        return card;
    });

    private static Control DockRight(Control control)
    {
        DockPanel.SetDock(control, Dock.Right);
        return control;
    }
}

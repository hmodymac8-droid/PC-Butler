// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>
/// Courier: send files to your other PCs and your phone, on the same network or over the
/// internet, by a six-digit ID. The same engine as the Windows and Android apps, so a Linux PC
/// pairs with both.
/// </summary>
internal sealed class CourierPage : Page
{
    private readonly TextBlock idText = Ui.Text("—", 34, bold: true, brush: Ui.Primary, wrap: false);
    private readonly TextBlock stateText = Ui.Muted("");
    private readonly Button toggle;
    private readonly TextBox connectId;
    private readonly StackPanel asks = Ui.Column(10);
    private readonly StackPanel devices = Ui.Column(8);
    private readonly StackPanel transfers = Ui.Column(8);
    private readonly StackPanel incoming = Ui.Column(8);
    private readonly TextBlock folderText = Ui.Muted("");
    private readonly DispatcherTimer timer;
    private string asksShown = "", devicesShown = "";

    public override string Title => T("Courier");

    public CourierPage()
    {
        toggle = Ui.Button(T("Start Courier"), Toggle, "primary");
        connectId = Ui.Field("", T("The other device's ID"), 180);
        connectId.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                await ConnectTyped();
        };
        var settings = Services.CourierSettings;
        var share = Ui.Check(T("Share the clipboard with connected devices"), settings.ShareClipboard, on => Services.UpdateCourier(saved => saved.ShareClipboard = on));
        var auto = Ui.Check(T("Start Courier when PC Butler opens"), settings.AutoStart, on => Services.UpdateCourier(saved => saved.AutoStart = on));

        var drop = new Border
        {
            Background = Ui.Secondary, CornerRadius = new CornerRadius(12), Padding = new Thickness(16),
            Child = Ui.Column(2, Ui.Text(T("Drop files here to send them"), 14.5, bold: true), Ui.Muted(T("They go to the connected device (you pick one when there are several)."), 12)),
        };
        Ui.AcceptDrops(drop, paths => _ = SendTo(null, paths));

        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(10,
                Ui.Row(18, Ui.Column(0, Ui.Muted(T("This PC's ID"), 12.5), idText),
                       Ui.Column(8, toggle, Ui.Button(T("Copy the ID"), async () => { if (Services.Node is { } node) await Ui.CopyText(node.Number); }, "link"))),
                stateText,
                Ui.Muted(T("Type this ID in Courier on your other PC or in the PC Butler phone app to connect. Files go straight between the two devices, encrypted; no server of ours sees them."), 12))),
            Ui.CardOf(asks).Hidden(),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Connect to a device")),
                Ui.Row(8, connectId, Ui.Button(T("Connect"), ConnectTyped, "primary")))),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Your devices")), devices, drop)),
            Ui.CardOf(Ui.Column(10, Ui.Row(10, Ui.Heading(T("Transfers")), Ui.Button(T("Clear finished"), () => { Services.Node?.ClearFinished(); Refresh(); }, "link")), transfers)),
            Ui.CardOf(Ui.Column(10, Ui.Heading(T("Settings")),
                Ui.Row(8, Ui.Muted(T("Received files go to:")), folderText,
                       Ui.Button(T("Open"), () => Shell.Open(Portal.ReceiveFolder(Services.CourierSettings)), "link"),
                       Ui.Button(T("Change…"), ChangeFolder, "link")),
                share, auto, incoming))));
        timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Refresh());
        Services.CourierChanged += Refresh;
        Refresh();
    }

    public override void Shown() => timer.Start();

    public override void Leave()
    {
        timer.Stop();
        Services.CourierChanged -= Refresh;
    }

    private async Task Toggle()
    {
        if (Services.Node is not null)
            await Services.StopCourier();
        else if (await Services.StartCourier() is { } problem)
            await Dialogs.Message(T("Courier"), problem);
        Refresh();
    }

    private async Task ConnectTyped()
    {
        var number = Portal.NormalizeNumber(connectId.Text ?? "");
        if (!Portal.IsNumber(number))
        {
            await Dialogs.Message(T("Courier"), T("An ID has six digits, like 123 456."));
            return;
        }
        if (Services.Node is null && await Services.StartCourier() is { } problem)
        {
            await Dialogs.Message(T("Courier"), problem);
            return;
        }
        if (Services.Node is not { } node)
            return;
        if (number == node.Number)
        {
            await Dialogs.Message(T("Courier"), T("That is this PC's own ID. Type the ID the other device shows in its Courier."));
            return;
        }
        node.ChangeSaved(settings =>
        {
            PortalSavedList.Add(settings, number, "");
            PortalSavedList.Find(settings, number)!.Stay = true;
        });
        node.Connect(number);
        connectId.Text = "";
        Refresh();
    }

    private async Task ChangeFolder()
    {
        if (await Ui.PickFolder(T("Where received files go"), Portal.ReceiveFolder(Services.CourierSettings)) is { } folder)
        {
            Services.UpdateCourier(saved => saved.Folder = folder);
            if (Services.Node is not null)
                await Dialogs.Message(T("Courier"), T("The new folder is used once Courier starts again."));
            Refresh();
        }
    }

    private static string Describe(PortalState state, string name) => T(state switch
    {
        PortalState.Connected => "Connected",
        PortalState.Connecting => "Connecting…",
        PortalState.Asking => "Asking {0} to let this PC in…",
        PortalState.WaitingForThem => "Waiting for {0} to allow this PC",
        PortalState.NeedsPassword => "{0} asks for a password.",
        PortalState.WrongPassword => "That password was not right. Type it again.",
        PortalState.NoDirectory => "This network blocks the public directory that IDs are looked up in.",
        PortalState.NotFound => "Not found: Courier is not running on {0}, or the ID is wrong. It tries again by itself.",
        PortalState.NoPath => "{0} was found, but the two networks would not let a link through. It tries again by itself.",
        _ => "Not connected",
    }, name);

    private void Refresh()
    {
        var node = Services.Node;
        var settings = Services.CourierSettings;
        toggle.Content = node is null ? T("Start Courier") : T("Stop Courier");
        toggle.Classes.Set("primary", node is null);
        idText.Text = node is null ? "— — —" : Portal.ShowNumber(node.Number);
        var ready = node?.Ready.Count ?? 0;
        stateText.Text = node is null ? T("Courier is off. Start it to send and receive files.")
            : ready > 0 ? T("Connected to {0} device(s).", ready) : T("Courier is on and waiting for your devices.");
        folderText.Text = Portal.ReceiveFolder(settings);
        ShowAsks(node);
        ShowDevices(node, settings);
        ShowTransfers(node);
        ShowIncoming(settings);
    }

    private void ShowAsks(PortalNode? node)
    {
        var pairings = node?.Pairings.Where(pairing => pairing is { Incoming: true, Code.Length: > 0, State: "waiting" }).ToList() ?? [];
        var requests = node?.Requests ?? [];
        var passwords = node?.PasswordAsks ?? [];
        var key = string.Join("|", pairings.Select(pairing => pairing.PeerId + pairing.Code)) + "#" + string.Join("|", requests.Select(request => request.Id))
                  + "#" + string.Join("|", passwords.Select(item => item.Number + item.Ask));
        if (key == asksShown)
            return;
        asksShown = key;
        asks.Children.Clear();
        ((Control)asks.Parent!).IsVisible = pairings.Count + requests.Count + passwords.Count > 0;
        foreach (var pairing in pairings)
            asks.Children.Add(Ui.Column(6,
                Ui.Text(T("{0} wants to connect to this PC", pairing.PeerName), 15, bold: true),
                Ui.Muted(T("Allow it only if you know that device. The other device shows this same code, if you want to check.")),
                Ui.Text(pairing.Code, 28, bold: true, brush: Ui.Primary),
                Ui.Row(8, Ui.Button(T("Allow"), () => { node!.Confirm(pairing); Refresh(); }, "primary"),
                       Ui.Button(T("Refuse"), () => { node!.Refuse(pairing); Refresh(); }))));
        foreach (var (number, ask) in passwords)
        {
            var typed = Ui.Field("", T("Password"), 200);
            typed.PasswordChar = '•';
            var name = node!.PeerOf(number)?.Name ?? Portal.ShowNumber(number);
            asks.Children.Add(Ui.Column(6,
                Ui.Text(T("{0} asks for a password", name), 15, bold: true),
                Ui.Muted(T(ask == PortalPasswordAsk.Wrong ? "That password was not right. Type it again." : "Type the password set on that PC for new PCs.")),
                Ui.Row(8, typed, Ui.Button(T("Connect"), () =>
                {
                    if ((typed.Text ?? "").Length > 0)
                        node.GivePassword(number, typed.Text!);
                    Refresh();
                }, "primary"))));
        }
        foreach (var request in requests)
            asks.Children.Add(Ui.Column(6,
                Ui.Text(T("{0} wants to send {1} file(s)", request.PeerName, request.Files), 15, bold: true),
                Ui.Muted($"{request.Name}  ·  {Ui.Size(request.Size)}"),
                Ui.Row(8, Ui.Button(T("Accept"), () => { node!.Accept(request.Id); Refresh(); }, "primary"),
                       Ui.Button(T("Refuse"), () => { node!.Refuse(request.Id); Refresh(); }))));
    }

    private void ShowDevices(PortalNode? node, PortalSettings settings)
    {
        var own = node?.Number ?? "";
        var numbers = settings.Saved.Where(saved => saved.Number != own).Select(saved => saved.Number).ToList();
        foreach (var peer in node?.Peers.Where(peer => peer.Trusted) ?? [])
            if (!numbers.Contains(peer.Number))
                numbers.Add(peer.Number);
        var rows = numbers.Select(number =>
        {
            var saved = PortalSavedList.Find(settings, number);
            var peer = node?.PeerOf(number);
            var name = saved is { Name.Length: > 0 } ? saved.Name : peer is { Name.Length: > 0 } ? peer.Name : Portal.ShowNumber(number);
            var state = node?.StateOf(number) ?? PortalState.NotConnected;
            var words = node is null ? T(saved?.Stay == true ? "Connects when Courier starts" : "Courier is off") : Describe(state, name);
            return (Number: number, Name: name, Peer: peer, State: state, Words: words, Auto: peer?.AutoAccept ?? false);
        }).ToList();
        var key = string.Join("|", rows.Select(row => $"{row.Number}{row.Name}{row.State}{row.Words}{row.Auto}"));
        if (key == devicesShown)
            return;
        devicesShown = key;
        devices.Children.Clear();
        if (rows.Count == 0)
            devices.Children.Add(Ui.Muted(T("No device yet. Connect one with its ID above.")));
        foreach (var row in rows)
        {
            var connected = row.State == PortalState.Connected && row.Peer is { Online: true };
            var actions = Ui.Row(4);
            if (connected && node is not null)
            {
                actions.Children.Add(Ui.Button(T("Send files…"), async () => await SendTo(row.Peer, await Ui.PickFiles(T("Send files…"))), "primary"));
                actions.Children.Add(Ui.Button(T("Send a folder…"), async () => await SendTo(row.Peer, await Ui.PickFolders(T("Send a folder…")))));
                actions.Children.Add(Ui.Check(T("Accept its files without asking"), row.Auto, on => node.SetAutoAccept(row.Peer!.Id, on)));
            }
            else if (node is not null && row.State == PortalState.NotConnected)
                actions.Children.Add(Ui.Button(T("Connect"), () =>
                {
                    node.ChangeSaved(saved =>
                    {
                        PortalSavedList.Add(saved, row.Number, "");
                        PortalSavedList.Find(saved, row.Number)!.Stay = true;
                    });
                    node.Connect(row.Number);
                    Refresh();
                }));
            actions.Children.Add(Ui.Button(T("Rename"), async () =>
            {
                if (await Dialogs.Prompt(T("Rename"), T("A name for this device:"), row.Name) is { } typed)
                    Change(saved => PortalSavedList.Rename(saved, row.Number, typed.Trim()));
            }, "link"));
            if (node is not null && row.State != PortalState.NotConnected)
                actions.Children.Add(Ui.Button(T("Disconnect"), async () => { await node.Disconnect(row.Number); Refresh(); }, "link"));
            actions.Children.Add(Ui.Button(T("Forget"), async () =>
            {
                if (!await Dialogs.Confirm(T("Courier"), T("Forget {0}? It will have to be allowed again to connect.", row.Name), "Forget"))
                    return;
                if (node is not null)
                    await node.Disconnect(row.Number, forget: true);
                else
                    Services.UpdateCourier(saved => PortalSavedList.Remove(saved, row.Number));
                Refresh();
            }, "link"));
            devices.Children.Add(Ui.Column(6,
                Ui.Row(10, Ui.Badge("", connected ? Ui.Primary : Ui.Dim, 12),
                       Ui.Column(0, Ui.Text(row.Name, 15, bold: true), Ui.Muted($"{Portal.ShowNumber(row.Number)}  ·  {row.Words}", 12))),
                actions).WithMargin(0, 0, 0, 8));
        }
    }

    private void Change(Action<PortalSettings> change)
    {
        if (Services.Node is { } node)
            node.ChangeSaved(change);
        else
            Services.UpdateCourier(change);
        devicesShown = "";
        Refresh();
    }

    private async Task SendTo(PortalPeer? peer, List<string> paths)
    {
        if (paths.Count == 0)
            return;
        if (Services.Node is not { } node)
        {
            await Dialogs.Message(T("Courier"), T("Start Courier and connect a device first."));
            return;
        }
        if (peer is null)
        {
            var ready = node.Ready;
            if (ready.Count == 0)
            {
                await Dialogs.Message(T("Courier"), T("No device is connected right now."));
                return;
            }
            if (ready.Count == 1)
                peer = ready[0];
            else if (await Dialogs.Choose(T("Send to"), "", ready.Select(item => item.Name).ToList()) is { } index)
                peer = ready[index];
            else
                return;
        }
        if (node.Send(peer, paths) is null)
            await Dialogs.Message(T("Courier"), T("{0} can't take files right now.", peer.Name));
        Refresh();
    }

    private void ShowTransfers(PortalNode? node)
    {
        transfers.Children.Clear();
        var list = node?.Transfers ?? [];
        if (list.Count == 0)
            transfers.Children.Add(Ui.Muted(T("Nothing sent or received yet.")));
        foreach (var transfer in list.Reverse().Take(30))
        {
            var share = transfer.Size > 0 ? (double)transfer.Done / transfer.Size : transfer.State == "done" ? 1 : 0;
            var held = transfer.Paused ? T("Paused") : transfer.PausedThere ? T("Paused on the other PC") : "";
            var state = transfer.State switch
            {
                "waiting" => T("Waiting for the other side to accept…"),
                "active" => held.Length > 0 ? held : $"{Ui.Size(transfer.Done)} / {Ui.Size(transfer.Size)}  ·  {Ui.Speed(transfer.Speed)}"
                            + (transfer.Remaining is { } left ? "  ·  " + T("{0} left", Time(left)) : ""),
                "done" => T("Done") + "  ·  " + Ui.Size(transfer.Size),
                "refused" => T("Refused"),
                "cancelled" => T("Cancelled"),
                _ => transfer.Note.Length > 0 ? transfer.Note : T(transfer.State),
            };
            var peerName = node?.Peers.FirstOrDefault(peer => peer.Id == transfer.Peer)?.Name is { Length: > 0 } known ? known : T("the other device");
            var actions = Ui.Row(4);
            if (transfer.Running)
            {
                if (transfer.State == "active")
                    actions.Children.Add(Ui.Button(transfer.Paused ? T("Resume") : T("Pause"), () => { if (transfer.Paused) transfer.Resume(); else transfer.Pause(); Refresh(); }, "link"));
                actions.Children.Add(Ui.Button(T("Cancel"), () => { transfer.Cancel(); Refresh(); }, "link"));
            }
            else if (transfer is { State: "done", Incoming: true } && (transfer.Paths.Count > 0 || transfer.Path.Length > 0))
            {
                var path = transfer.Paths.Count == 1 ? transfer.Paths[0] : transfer.Path.Length > 0 ? transfer.Path : transfer.Paths[0];
                actions.Children.Add(Ui.Button(T("Open"), () => Shell.Open(path), "link"));
                actions.Children.Add(Ui.Button(T("Show in folder"), () => Shell.Reveal(path), "link"));
            }
            transfers.Children.Add(Ui.Column(4,
                Ui.Text((transfer.Incoming ? "↓  " : "↑  ") + transfer.Name, 14, bold: true, wrap: false),
                Ui.Muted((transfer.Incoming ? T("From {0}", peerName) : T("To {0}", peerName)) + "  ·  " + state, 12),
                new ProgressBar { Minimum = 0, Maximum = 1, Value = share, IsVisible = transfer.State == "active" },
                actions));
        }
    }

    private static string Time(TimeSpan time) =>
        time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";

    private string incomingShown = "";

    private void ShowIncoming(PortalSettings settings)
    {
        var key = settings.Incoming + settings.Password.Length;
        if (key == incomingShown)
            return;
        incomingShown = key;
        incoming.Children.Clear();
        var ask = new RadioButton { Content = T("Ask me each time a new device wants to connect"), IsChecked = settings.Incoming != PortalSettings.WithPassword, GroupName = "incoming" };
        var password = new RadioButton { Content = T("Let in devices that know a password"), IsChecked = settings.Incoming == PortalSettings.WithPassword, GroupName = "incoming" };
        ask.IsCheckedChanged += (_, _) =>
        {
            if (ask.IsChecked == true)
                SetRule(PortalSettings.Ask, Services.CourierSettings.Password);
        };
        password.IsCheckedChanged += async (_, _) =>
        {
            if (password.IsChecked != true)
                return;
            if (Services.CourierSettings.Password.Length > 0)
                SetRule(PortalSettings.WithPassword, Services.CourierSettings.Password);
            else
                await NewPassword();
        };
        incoming.Children.Add(Ui.Text(T("New devices"), 14, bold: true));
        incoming.Children.Add(ask);
        incoming.Children.Add(password);
        if (settings.Incoming == PortalSettings.WithPassword)
            incoming.Children.Add(Ui.Button(T("Change the password…"), NewPassword, "link"));
    }

    private static void SetRule(string rule, string hash)
    {
        Services.UpdateCourier(saved => (saved.Incoming, saved.Password) = (rule, hash));
        Services.Node?.UseIncoming(rule, hash);
    }

    private async Task NewPassword()
    {
        var typed = await Dialogs.Prompt(T("Password for new devices"), T("Devices that type this password are let in without asking. At least 4 characters."), password: true);
        if (typed is { Length: >= 4 })
            SetRule(PortalSettings.WithPassword, Portal.HashPassword(typed));
        incomingShown = "";
        Refresh();
    }
}

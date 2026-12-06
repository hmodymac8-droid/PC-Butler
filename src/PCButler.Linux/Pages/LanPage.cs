// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>Every device on the local network: its address, maker, a guess at what it is, and its open services.</summary>
internal sealed class LanPage : Page
{
    private readonly StackPanel devices = Ui.Column(4);
    private readonly TextBlock status = Ui.Muted("");
    private readonly ProgressBar progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };
    private CancellationTokenSource? cancel;

    public override string Title => T("Scan LAN");

    public LanPage()
    {
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(10,
                Ui.Row(8, Ui.Button(T("Scan the network"), Scan, "primary"), Ui.Button(T("Stop"), () => cancel?.Cancel())),
                progress, status)),
            Ui.CardOf(devices)));
        Show(LanBook.Remembered(), null);
    }

    public override void Leave() => cancel?.Cancel();

    private async Task Scan()
    {
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        progress.IsVisible = true;
        progress.Value = 0;
        status.Text = T("Looking for devices…");
        try
        {
            var (network, found) = await LanScanner.Scan((done, all) => Ui.OnUi(() => progress.Value = all > 0 ? (double)done / all : 0), cancel.Token);
            if (network is null)
            {
                status.Text = T("This PC is not on a network.");
                return;
            }
            Show(LanBook.Merge(found), network);
        }
        catch (OperationCanceledException)
        {
            status.Text = T("Stopped.");
        }
        finally
        {
            progress.IsVisible = false;
        }
    }

    private void Show(List<LanDevice> list, LanNetwork? network)
    {
        devices.Children.Clear();
        var online = list.Count(device => device.Online);
        if (network is not null)
            status.Text = T("{0} device(s) online on {1}.", online, network.ToString());
        else if (list.Count > 0)
            status.Text = T("Devices seen before. Scan to see which are online now.");
        if (list.Count == 0)
            devices.Children.Add(Ui.Muted(T("No device yet. Scan the network to see what is on it.")));
        foreach (var device in list.OrderByDescending(device => device.Online).ThenByDescending(device => device.IsThisPc || device.IsGateway).ThenBy(device => device.IpNumber))
        {
            var name = device.IsThisPc ? T("This PC") : device.DisplayName.Length > 0 ? device.DisplayName : T("Unknown device");
            var ports = device.OpenPorts.Count > 0
                ? string.Join(", ", device.OpenPorts.Select(port => LanScanner.Ports.FirstOrDefault(entry => entry.Port == port) is { Meaning.Length: > 0 } known ? $"{port} {T(known.Meaning)}" : port.ToString()))
                : "";
            var details = string.Join("  ·  ", new[] { device.Ip, device.Mac, device.Vendor, device.Kind.Length > 0 ? T(device.Kind) : "", device.PingMs >= 0 ? $"{device.PingMs} {T("ms")}" : "" }.Where(part => part.Length > 0));
            var row = Ui.Row(12,
                Ui.Badge(device.IsGateway ? "R" : device.IsThisPc ? "★" : "•", device.Online ? Ui.Primary : Ui.Dim, 30),
                Ui.Column(1, Ui.Text(name + (device.IsGateway ? "  (" + T("Router") + ")" : ""), 14, bold: true), Ui.Muted(details, 12),
                          ports.Length > 0 ? Ui.Muted(T("Open: {0}", ports), 11.5) : null));
            if (!device.IsThisPc)
            {
                var target = device;
                row.Children.Add(Ui.Button(T("Rename"), async () =>
                {
                    if (await Dialogs.Prompt(T("Rename"), T("A name for this device:"), target.Name) is { } typed)
                    {
                        LanBook.Rename(target, typed.Trim());
                        target.Name = typed.Trim();
                        Show(list, network);
                    }
                }, "link"));
            }
            devices.Children.Add(row.WithMargin(0, 4, 0, 4));
        }
    }
}

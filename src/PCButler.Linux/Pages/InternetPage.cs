// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using Avalonia.Controls;
using PCButler.Core;

namespace PCButler.Linux.Pages;

/// <summary>The connection: a speed test (Cloudflare's servers, as on Windows), its past results, and this PC's addresses.</summary>
internal sealed class InternetPage : Page
{
    private readonly TextBlock download = Ui.Text("—", 30, bold: true, brush: Ui.Primary);
    private readonly TextBlock upload = Ui.Text("—", 30, bold: true, brush: Ui.Blue);
    private readonly TextBlock ping = Ui.Text("—", 30, bold: true, brush: Ui.Amber);
    private readonly TextBlock stage = Ui.Muted("");
    private readonly ProgressBar progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };
    private readonly StackPanel history = Ui.Column(4);
    private readonly TextBlock local = Ui.Text("…", 15, bold: true);
    private readonly TextBlock outside = Ui.Text("…", 15, bold: true);
    private CancellationTokenSource? cancel;

    public override string Title => T("Internet");

    public InternetPage()
    {
        static Control Figure(string label, TextBlock value, string unit) => Ui.Column(2, Ui.Muted(T(label), 12.5), value, Ui.Muted(T(unit), 12)).WithWidth(190);
        Content = Scroll(Ui.Column(0,
            Ui.CardOf(Ui.Column(14,
                Ui.Row(10, Figure("Download", download, "Mbit/s"), Figure("Upload", upload, "Mbit/s"), Figure("Response time", ping, "ms")),
                Ui.Row(8, Ui.Button(T("Test the speed"), Test, "primary"), Ui.Button(T("Stop"), () => cancel?.Cancel())),
                progress, stage,
                Ui.Muted(T("The test uses Cloudflare's public speed-test servers. Nothing about this PC is sent."), 12))),
            Ui.CardOf(Ui.Column(8, Ui.Heading(T("Addresses")),
                Ui.Row(10, Ui.Muted(T("On your network:")), local),
                Ui.Row(10, Ui.Muted(T("On the internet:")), outside))),
            Ui.CardOf(Ui.Column(8, Ui.Row(10, Ui.Heading(T("Earlier tests")),
                Ui.Button(T("Clear"), () => { SpeedTest.ClearHistory(); ShowHistory(); }, "link")), history))));
        ShowHistory();
        _ = ShowAddresses();
    }

    public override void Leave() => cancel?.Cancel();

    private async Task ShowAddresses()
    {
        local.Text = NetworkAddresses.Local() is { Length: > 0 } address ? address : T("Not connected");
        var shown = await NetworkAddresses.Public();
        outside.Text = shown.Length > 0 ? shown : T("Not connected");
    }

    private void ShowHistory()
    {
        history.Children.Clear();
        var results = SpeedTest.History();
        if (results.Count == 0)
            history.Children.Add(Ui.Muted(T("No test yet.")));
        foreach (var result in Enumerable.Reverse(results).Take(20))
            history.Children.Add(Ui.Row(18, Ui.Muted(result.Time, 12.5).WithWidth(140),
                Ui.Text($"↓ {result.Download:0.#}", 13.5, brush: Ui.Primary).WithWidth(90),
                Ui.Text($"↑ {result.Upload:0.#}", 13.5, brush: Ui.Blue).WithWidth(90),
                Ui.Text($"{result.Ping} {T("ms")}", 13.5, brush: Ui.Amber)));
    }

    private async Task Test()
    {
        cancel?.Cancel();
        cancel = new CancellationTokenSource();
        progress.IsVisible = true;
        (download.Text, upload.Text, ping.Text) = ("…", "…", "…");
        try
        {
            var result = await SpeedTest.Run((step, share) => Ui.OnUi(() =>
            {
                stage.Text = T(step);
                progress.Value = share;
            }), cancel.Token);
            download.Text = result.Download.ToString("0.#");
            upload.Text = result.Upload.ToString("0.#");
            ping.Text = result.Ping.ToString();
            stage.Text = "";
            SpeedTest.Remember(result);
            ShowHistory();
        }
        catch (OperationCanceledException)
        {
            stage.Text = T("Stopped.");
        }
        catch (HttpRequestException error)
        {
            stage.Text = T("The test could not reach the servers.") + " " + error.Message;
        }
        finally
        {
            progress.IsVisible = false;
        }
    }
}

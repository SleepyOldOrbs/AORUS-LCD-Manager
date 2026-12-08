using System.Windows;
using System.Windows.Controls;

namespace AorusLcdManager;

public partial class TelemetryView : UserControl
{
    private CancellationTokenSource active;
    private Task polling = Task.CompletedTask;

    public TelemetryView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdatePolling();
        Unloaded += (_, _) => active?.Cancel();
        IsVisibleChanged += (_, _) => UpdatePolling();
    }

    private void UpdatePolling()
    {
        if (!IsLoaded || !IsVisible)
        {
            active?.Cancel();
            return;
        }

        if (active is { IsCancellationRequested: false })
            return;

        var session = new CancellationTokenSource();
        active = session;
        ClearValues("Waiting for NVIDIA metrics…");
        polling = PollAfterAsync(polling, session);
    }

    private async Task PollAfterAsync(Task previous, CancellationTokenSource session)
    {
        // If the tab was reopened, allow the previous NVML session to shut down first.
        await previous;
        var token = session.Token;
        try
        {
            await Task.Run(async () =>
            {
                using var monitor = new NvidiaMonitor();
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
                do
                {
                    var sample = monitor.Sample();
                    await Dispatcher.InvokeAsync(() => Display(sample), System.Windows.Threading.DispatcherPriority.Background, token);
                } while (await timer.WaitForNextTickAsync(token));
            }, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            if (!token.IsCancellationRequested)
                ClearValues(error is InvalidOperationException ? error.Message : "NVIDIA monitoring is unavailable in this driver.");
        }
        finally
        {
            if (ReferenceEquals(active, session))
                active = null;
            session.Dispose();
        }
    }

    private void Display(GpuSample sample)
    {
        Temperature.Text = sample.TemperatureCelsius is uint degrees ? $"{degrees} °C" : "—";
        Clock.Text = sample.ClockMegahertz is uint clock ? $"{clock:N0} MHz" : "—";
        Load.Text = sample.LoadPercent is uint load ? $"{load}%" : "—";
        Power.Text = sample.PowerWatts is double watts ? $"{watts:N1} W" : "—";
        MemoryClock.Text = sample.MemoryClockMegahertz is uint memory ? $"{memory:N0} MHz" : "—";
        MemoryLoad.Text = sample.MemoryLoadPercent is uint memoryLoad ? $"{memoryLoad}%" : "—";
        Status.Text = feed == null ? "NVIDIA driver readings · Preview on this PC" : "NVIDIA driver readings";
    }

    private void ClearValues(string message)
    {
        Temperature.Text = Clock.Text = Load.Text = Power.Text = MemoryClock.Text = MemoryLoad.Text = "—";
        Status.Text = message;
    }

    // The LCD feed runs independently of this tab's preview polling, until it is switched off,
    // the app closes or any exchange fails.
    private CancellationTokenSource feed;
    private bool changingSwitch;

    // True while the feed holds the panel to select widgets, save and verify the first reading.
    internal bool FeedPreparing { get; private set; }

    internal void StopFeed() => feed?.Cancel();

    /// <summary>Shows why the window did not close after the feed's current status; it goes with the next update.</summary>
    internal void ShowCloseBlocked(string message)
    {
        if (!FeedPreparing || FeedStatus.Text.EndsWith(message, StringComparison.Ordinal)) return;
        FeedStatus.Text = $"{FeedStatus.Text} {message}";
        LiveRegion.Announce(FeedStatus);
    }

    // Set when the owner turns the switch off, so the readings are removed once the feed loop has ended.
    private bool hideWhenStopped;

    private async void FeedToggled(object sender, RoutedEventArgs e)
    {
        if (changingSwitch) return;
        if (FeedSwitch.IsChecked != true)
        {
            if (feed == null)
                await HideReadingsAsync();
            else
            {
                hideWhenStopped = true;
                feed.Cancel();
            }
            return;
        }
        if (feed != null) return;

        var session = new CancellationTokenSource();
        feed = session;
        CancellationToken token = session.Token;
        hideWhenStopped = false;
        FeedPreparing = true;
        FeedSwitch.IsEnabled = HideButton.IsEnabled = false;
        FeedStatus.Text = "Preparing the LCD…";
        try
        {
            await Task.Run(async () =>
            {
                string state = WindowsPanel.PrepareFeed();
                using var monitor = new NvidiaMonitor();
                WindowsPanel.SendFirstFeed(state, monitor.Sample());
                await Dispatcher.InvokeAsync(() =>
                {
                    FeedPreparing = false;
                    FeedSwitch.IsEnabled = true;
                    FeedStatus.Text = "Showing live readings on the LCD.";
                });

                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
                while (await timer.WaitForNextTickAsync(token))
                {
                    bool sent = WindowsPanel.TrySendFeed(monitor.Sample());
                    await Dispatcher.InvokeAsync(() => FeedStatus.Text = sent
                        ? $"Showing live readings on the LCD · updated {DateTime.Now:T}"
                        : "Waiting for another LCD operation to finish…");
                }
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            FeedStatus.Text = "LCD feed stopped.";
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException
            or EntryPointNotFoundException or System.ComponentModel.Win32Exception)
        {
            FeedStatus.Text = $"LCD feed stopped. {error.Message}";
        }
        finally
        {
            FeedPreparing = false;
            feed = null;
            session.Dispose();
            changingSwitch = true;
            FeedSwitch.IsChecked = false;
            FeedSwitch.IsEnabled = HideButton.IsEnabled = true;
            changingSwitch = false;
        }

        if (hideWhenStopped)
        {
            hideWhenStopped = false;
            await HideReadingsAsync();
        }
    }

    private async void HideClick(object sender, RoutedEventArgs e)
    {
        if (feed == null)
            await HideReadingsAsync();
    }

    private async Task HideReadingsAsync()
    {
        FeedPreparing = true;
        FeedSwitch.IsEnabled = HideButton.IsEnabled = false;
        FeedStatus.Text = "Removing readings from the LCD…";
        try
        {
            await Task.Run(WindowsPanel.HideReadings);
            FeedStatus.Text = "Readings removed from the LCD and saved.";
        }
        catch (Exception error) when (error is InvalidOperationException or DllNotFoundException
            or EntryPointNotFoundException or System.ComponentModel.Win32Exception)
        {
            FeedStatus.Text = $"Could not remove the readings. {error.Message}";
        }
        finally
        {
            FeedPreparing = false;
            FeedSwitch.IsEnabled = HideButton.IsEnabled = true;
        }
    }
}

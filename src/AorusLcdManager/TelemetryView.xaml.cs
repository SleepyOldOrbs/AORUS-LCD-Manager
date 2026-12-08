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
        Status.Text = "NVIDIA driver readings · Preview on this PC";
    }

    private void ClearValues(string message)
    {
        Temperature.Text = Clock.Text = Load.Text = Power.Text = "—";
        Status.Text = message;
    }
}

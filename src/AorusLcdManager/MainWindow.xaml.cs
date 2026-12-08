using System.ComponentModel;
using System.Windows;

namespace AorusLcdManager;

public partial class MainWindow : Window
{
    private readonly WindowsPanel panel = new();
    private bool busy;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += DetectBoard;
    }

    private async void DetectBoard(object sender, RoutedEventArgs e)
    {
        Loaded -= DetectBoard;
        try
        {
            bool matched = await Task.Run(WindowsPanel.BoardPresent);
            BoardText.Text = matched
                ? "RTX 5080 MASTER ICE detected"
                : "No matching RTX 5080 MASTER ICE detected";
            Controls.IsEnabled = matched;
        }
        catch (Exception error)
        {
            BoardText.Text = "Graphics card detection failed";
            StatusText.Text = error.Message;
        }
    }

    private void SelectionChanged(object sender, RoutedEventArgs e)
    {
        ApplyButton.IsEnabled = true;
    }

    private async void ReadClick(object sender, RoutedEventArgs e) => await AccessPanel(null);

    private void CheckBusClick(object sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = WindowsPanel.FindBusConflict() ?? "No competing LCD or lighting client detected.";
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            StatusText.Text = $"Bus access could not be checked. {error.Message}";
        }
    }

    private async void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (OriginalChoice.IsChecked == true)
            await AccessPanel(Screen.OriginalLoop);
        else if (BuiltInChoice.IsChecked == true)
            await AccessPanel(Screen.BuiltIn2);
        else if (AnimationChoice.IsChecked == true)
            await AccessPanel(Screen.UploadedAnimation);
    }

    private void UploadFinished(object sender, bool succeeded)
    {
        if (succeeded)
        {
            FirmwareText.Text = "Legacy LCD firmware F1.2";
            CurrentScreen.Text = Describe(Screen.UploadedAnimation);
            StatusText.Text = "Animation uploaded. Screen confirmed by readback.";
        }
        else
        {
            CurrentScreen.Text = "Screen unconfirmed";
            StatusText.Text = "Upload did not complete. See the Image preview tab.";
        }
    }

    private static string Describe(Screen screen) => screen switch
    {
        Screen.OriginalLoop => "Original animation loop",
        Screen.BuiltIn2 => "Built-in screen 2",
        _ => "Uploaded animation",
    };

    private async Task AccessPanel(Screen? screen)
    {
        if (busy) return;
        busy = true;
        Controls.IsEnabled = false;
        StatusText.Text = screen.HasValue ? "Checking firmware and applying screen…" : "Checking the panel…";
        try
        {
            Screen current = await Task.Run(() => panel.Access(screen));
            FirmwareText.Text = "Legacy LCD firmware F1.2";
            CurrentScreen.Text = Describe(current);
            StatusText.Text = "Panel on. Screen confirmed by readback.";
        }
        catch (Exception error)
        {
            CurrentScreen.Text = "Screen unconfirmed";
            FirmwareText.Text = "Panel check incomplete";
            StatusText.Text = error.Message;
        }
        finally
        {
            busy = false;
            Controls.IsEnabled = true;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (busy || ImageTab.Uploading || TelemetryTab.FeedPreparing)
        {
            StatusText.Text = "Wait for the current LCD operation to finish.";
            e.Cancel = true;
        }
        else
            TelemetryTab.StopFeed();

        base.OnClosing(e);
    }
}

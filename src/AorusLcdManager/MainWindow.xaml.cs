using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace AorusLcdManager;

public partial class MainWindow : Window
{
    private Brush Detected => (Brush)FindResource("AccentBrush");
    private Brush NotDetected => (Brush)FindResource("WarningBrush");

    private readonly WindowsPanel panel = new();
    private bool busy;

    public MainWindow()
    {
        InitializeComponent();
        // The Library scrolls; keep the whole window on smaller screens.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        LibraryTab.ItemChosen += LibraryItemChosen;
        Loaded += DetectBoard;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Dark title bar (Windows 10 20H1 and later) in the design's chrome colour (Windows 11). Failures leave the default.
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int dark = 1, caption = 0x0016110E; // COLORREF 0x00BBGGRR for #0E1116
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private async void DetectBoard(object sender, RoutedEventArgs e)
    {
        Loaded -= DetectBoard;
        try
        {
            bool matched = await Task.Run(WindowsPanel.BoardPresent);
            BoardText.Text = matched
                ? "RTX 5080 MASTER ICE detected"
                : "No matching RTX 5080 MASTER ICE detected";
            BoardDot.Fill = matched ? Detected : NotDetected;
            Controls.IsEnabled = matched;
        }
        catch (Exception error)
        {
            BoardText.Text = "Graphics card detection failed";
            BoardDot.Fill = NotDetected;
            StatusText.Text = error.Message;
        }
    }

    // Shows the view matching the sidebar selection. The selection can't be cleared (Ctrl+click), so one view always shows.
    private void NavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TelemetryPage == null) return; // Initial selection while the XAML loads; the markup sets the first view.
        if (Nav.SelectedIndex < 0)
        {
            Nav.SelectedItem = e.RemovedItems.Count > 0 ? e.RemovedItems[0] : Nav.Items[0];
            return;
        }

        UIElement[] views = [ScreenPage, LibraryTab, ImagePage, TelemetryPage];
        for (int i = 0; i < views.Length; i++)
            views[i].Visibility = i == Nav.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }

    // The library only loads media into the Image view; uploading stays behind the Image view's own confirmation.
    private async void LibraryItemChosen(object sender, LibraryItem item)
    {
        if (ImageTab.Busy)
        {
            LibraryTab.ShowStatus(LibraryText.Busy);
            return;
        }

        Nav.SelectedItem = ImageNav;
        await ImageTab.OpenAsync(() => LibraryCatalog.Open(item), item.Name);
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
        LibraryTab.ClearBusyStatus();
        if (succeeded)
        {
            FirmwareText.Text = "Legacy LCD firmware F1.2";
            CurrentScreen.Text = Describe(Screen.UploadedAnimation);
            StatusText.Text = "Animation uploaded. Screen confirmed by readback.";
        }
        else
        {
            CurrentScreen.Text = "Screen unconfirmed";
            StatusText.Text = "Upload did not complete. See the Image view.";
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
            const string wait = "Wait for the current LCD operation to finish.";
            StatusText.Text = wait;
            // Bring up the view that owns the operation and say it there too, so the message is never written only
            // to a hidden view.
            if (ImageTab.Uploading)
            {
                ImageTab.ShowCloseBlocked(wait);
                Nav.SelectedItem = ImageNav;
            }
            else if (TelemetryTab.FeedPreparing)
            {
                TelemetryTab.ShowCloseBlocked(wait);
                Nav.SelectedItem = TelemetryNav;
            }
            else
                Nav.SelectedItem = ScreenNav;
            e.Cancel = true;
        }
        else
            TelemetryTab.StopFeed();

        base.OnClosing(e);
    }
}

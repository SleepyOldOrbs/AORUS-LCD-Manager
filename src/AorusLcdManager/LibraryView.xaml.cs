using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AorusLcdManager;

/// <summary>
/// The Library: the built-in starter animations and one folder of the owner's own images. Choosing an item only
/// raises <see cref="ItemChosen"/>; the library never uploads anything.
/// </summary>
public partial class LibraryView : UserControl
{
    private readonly ObservableCollection<LibraryTile> starterTiles = [];
    private readonly ObservableCollection<LibraryTile> folderTiles = [];
    private readonly DispatcherTimer animation = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly AppSettings settings = AppSettings.Load();
    private bool started;
    private int scanGeneration;

    /// <summary>Raised on the UI thread when a usable item is chosen.</summary>
    internal event EventHandler<LibraryItem> ItemChosen;

    public LibraryView()
    {
        InitializeComponent();
        StarterTiles.ItemsSource = starterTiles;
        FolderTiles.ItemsSource = folderTiles;
        animation.Tick += Animate;
        IsVisibleChanged += (_, _) => VisibilityChanged();
        Unloaded += (_, _) => animation.Stop();
    }

    /// <summary>Shows a message in the library's status line.</summary>
    internal void ShowStatus(string message)
    {
        LibraryStatus.Text = message;
        StatusBar.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        if (!string.IsNullOrEmpty(message))
            UIElementAutomationPeer.FromElement(LibraryStatus)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // Decoding starts the first time the Library is shown, so app start-up does no library work.
    private async void VisibilityChanged()
    {
        UpdateAnimation();
        if (!IsVisible || started) return;
        started = true;

        foreach (var item in LibraryCatalog.Starter())
            starterTiles.Add(new LibraryTile(item));
        Task folder = RescanAsync();
        await LoadThumbnailsAsync(starterTiles, () => true);
        await folder;
    }

    private async Task RescanAsync()
    {
        int generation = ++scanGeneration;
        folderTiles.Clear();
        EmptyFolderText.Visibility = Visibility.Collapsed;
        string folder = settings.LibraryFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            ShowPrompt(missingFolder: null);
            return;
        }

        PromptCard.Visibility = Visibility.Collapsed;
        FolderLine.Visibility = FolderActions.Visibility = Visibility.Visible;
        FolderText.Text = $"{folder}  ·  Scanning…";
        FolderText.ToolTip = folder;
        RefreshButton.IsEnabled = false;
        FolderScan scan;
        try { scan = await Task.Run(() => LibraryCatalog.ScanFolder(folder)); }
        catch (Exception error)
        {
            // Safety net: the callers are async void and the Library stays usable during an upload, so an
            // unexpected failure here must never escape and end the process.
            if (generation == scanGeneration)
            {
                folderTiles.Clear();
                EmptyFolderText.Visibility = Visibility.Collapsed;
                ShowPrompt(missingFolder: folder, title: "Could not read the folder");
                ShowStatus($"Could not read the folder. {error.Message}");
            }
            return;
        }
        finally
        {
            if (generation == scanGeneration) RefreshButton.IsEnabled = true;
        }
        if (generation != scanGeneration) return;

        if (!scan.Found)
        {
            ShowPrompt(missingFolder: folder);
            return;
        }

        FolderText.Text = LibraryText.FolderLine(scan);
        EmptyFolderText.Visibility = scan.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var item in scan.Items)
            folderTiles.Add(new LibraryTile(item));
        await LoadThumbnailsAsync(folderTiles.ToArray(), () => generation == scanGeneration);
    }

    // With no folder set, prompts to add one; a remembered folder that is missing or unreadable is named. The title
    // defaults to "Folder not found"; an unexpected read failure passes its own.
    private void ShowPrompt(string missingFolder, string title = "Folder not found")
    {
        FolderLine.Visibility = FolderActions.Visibility = Visibility.Collapsed;
        PromptCard.Visibility = Visibility.Visible;
        PromptRefresh.Visibility = missingFolder == null ? Visibility.Collapsed : Visibility.Visible;
        if (missingFolder == null)
        {
            PromptGlyph.Text = "\uE8F4";
            PromptGlyph.Foreground = (Brush)FindResource("AccentStrongBrush");
            PromptDisc.Fill = (Brush)FindResource("AccentSoftBrush");
            PromptTitle.Text = "Add a folder of your own GIFs";
            PromptText.Text = "Choose one folder, such as where you save the GIFs you make. " +
                "Its PNG, JPEG, BMP and GIF files show up here.";
        }
        else
        {
            PromptGlyph.Text = "\uE7BA";
            PromptGlyph.Foreground = (Brush)FindResource("WarningBrush");
            PromptDisc.Fill = (Brush)FindResource("WarningSoftBrush");
            PromptTitle.Text = title;
            PromptText.Text = LibraryText.NotFound(missingFolder) +
                "\nReconnect the drive and choose Refresh, or add another folder.";
        }
    }

    private async Task LoadThumbnailsAsync(IReadOnlyList<LibraryTile> tiles, Func<bool> current)
    {
        foreach (var tile in tiles)
        {
            LibraryThumbnail thumbnail;
            // Build already turns decode failures into null; anything else also shows the placeholder rather than
            // escaping (see RescanAsync).
            try { thumbnail = await Task.Run(() => LibraryThumbnail.Build(tile.Item)); }
            catch (Exception) { thumbnail = null; }
            if (!current()) return;
            tile.SetThumbnail(thumbnail);
            UpdateAnimation();
        }
    }

    // One timer animates every thumbnail and runs only while the Library is on screen.
    private void UpdateAnimation()
    {
        bool any = starterTiles.Concat(folderTiles).Any(t => t.Thumbnail?.Animated == true);
        if (IsVisible && any)
            animation.Start();
        else
            animation.Stop();
    }

    private void Animate(object sender, EventArgs e)
    {
        long elapsed = clock.ElapsedMilliseconds;
        foreach (var tile in starterTiles)
            tile.ShowFrameAt(elapsed);
        foreach (var tile in folderTiles)
            tile.ShowFrameAt(elapsed);
    }

    private void TileClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: LibraryTile { Usable: true } tile }) return;
        ShowStatus(null);
        ItemChosen?.Invoke(this, tile.Item);
    }

    private async void AddFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder of your own GIFs" };
        if (Directory.Exists(settings.LibraryFolder))
            dialog.InitialDirectory = settings.LibraryFolder;
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        ShowStatus(null);
        settings.LibraryFolder = dialog.FolderName;
        try
        {
            settings.Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"The folder is shown now but could not be remembered for next time. {error.Message}");
        }
        await RescanAsync();
    }

    private async void RefreshClick(object sender, RoutedEventArgs e)
    {
        ShowStatus(null);
        await RescanAsync();
    }

    private async void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        string folder = settings.LibraryFolder;
        if (!Directory.Exists(folder))
        {
            await RescanAsync();
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = false });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            ShowStatus($"Could not open the folder. {error.Message}");
        }
    }
}

/// <summary>One item on screen: the catalogue entry plus its thumbnail and current frame.</summary>
internal sealed class LibraryTile(LibraryItem item) : INotifyPropertyChanged
{
    private ImageSource frame;
    private bool showPlaceholder;
    private int index;

    public event PropertyChangedEventHandler PropertyChanged;

    internal LibraryItem Item { get; } = item;
    public string Name => Item.Name;
    public string Error => Item.Error;
    public bool Usable => Item.Error == null;
    public bool HasError => Item.Error != null;
    internal LibraryThumbnail Thumbnail { get; private set; }

    public ImageSource Frame
    {
        get => frame;
        private set { frame = value; Changed(); }
    }

    /// <summary>True when nothing could be decoded to show, so the dashed placeholder stands in.</summary>
    public bool ShowPlaceholder
    {
        get => showPlaceholder;
        private set { showPlaceholder = value; Changed(); }
    }

    internal void SetThumbnail(LibraryThumbnail thumbnail)
    {
        Thumbnail = thumbnail;
        index = 0;
        Frame = thumbnail?.Frames[0];
        ShowPlaceholder = thumbnail == null;
    }

    internal void ShowFrameAt(long elapsedMs)
    {
        if (Thumbnail is not { Animated: true } clip) return;
        int next = clip.FrameAt(elapsedMs);
        if (next == index) return;
        index = next;
        Frame = clip.Frames[next];
    }

    // Screen readers name the list entry after the item.
    public override string ToString() => Name;

    private void Changed([CallerMemberName] string name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

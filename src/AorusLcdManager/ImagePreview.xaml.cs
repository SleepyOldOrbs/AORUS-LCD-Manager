using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AorusLcdManager;

public partial class ImagePreview : UserControl
{
    private readonly DispatcherTimer playback = new(DispatcherPriority.Background);
    private PreviewMedia media;
    private int index;
    private int completedRepeats;
    private bool playing;
    private bool finished;
    private bool working;
    private string sourceName;
    private int checkGeneration;
    private bool checking;
    private UploadEstimate estimate;
    private string closeNote;

    // Raised on the UI thread after an upload attempt; the argument is true when the panel confirmed it.
    public event EventHandler<bool> UploadFinished;
    internal bool Uploading { get; private set; }

    /// <summary>True while an import, export or upload runs; new media cannot be opened then.</summary>
    internal bool Busy => working || Uploading;

    public ImagePreview()
    {
        InitializeComponent();
        playback.Tick += Advance;
        IsVisibleChanged += (_, _) => ScheduleFrame();
        Unloaded += (_, _) => playback.Stop();
    }

    private async void OpenClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open an image for the LCD",
            Filter = "Images and animations (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            await ImportAsync(dialog.FileName);
    }

    private void ImageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = !working && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 }
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void ImageDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
            await ImportAsync(paths[0]);
    }

    private Task ImportAsync(string path) => OpenAsync(() => File.OpenRead(path), Path.GetFileName(path));

    /// <summary>
    /// Loads media into the preview, resets the crop and starts the upload check. Used by Open image…, drag and drop
    /// and the Library. Does nothing while an import, export or upload runs.
    /// </summary>
    internal async Task OpenAsync(Func<Stream> open, string displayName)
    {
        if (working) return;
        SetWorking(true);
        ImageStatus.Text = "Opening image…";
        try
        {
            PreviewMedia loaded = await Task.Run(() =>
            {
                using var stream = open();
                return PreviewMedia.Load(stream);
            });

            // Render before replacing the current image so decode errors preserve the prior preview.
            var first = loaded.Frames[0].Image;
            PreviewImage.Source = ImageRaster.Render(first, 1, .5, .5);
            media = null;
            ResetCrop();
            media = loaded;
            sourceName = Path.GetFileNameWithoutExtension(displayName);
            index = completedRepeats = 0;
            finished = false;
            playing = loaded.Frames.Count > 1;
            string details = $"{displayName}  ·  {first.PixelWidth} × {first.PixelHeight}";
            FileDetails.Text = playing ? $"{details}  ·  {loaded.Frames.Count} frames" : details;
            DropHint.Visibility = Visibility.Collapsed;
            PlaybackButton.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
            PlaybackButton.Content = "Pause";
            ImageStatus.Text = playing ? "Preview uses the GIF’s frame delays" : "Preview on this PC";
            StartUploadCheck(0);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or InvalidDataException or FormatException or NotSupportedException or ArgumentException
            or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            ImageStatus.Text = $"Could not open the image. {error.Message}";
        }
        finally
        {
            SetWorking(false);
        }
    }

    private async void ExportClick(object sender, RoutedEventArgs e)
    {
        if (media == null || working) return;
        var dialog = new SaveFileDialog
        {
            Title = "Export LCD media payload",
            Filter = "LCD payload archive (*.zip)|*.zip",
            FileName = sourceName + "-LCD",
            AddExtension = true,
            DefaultExt = ".zip",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
            return;

        var current = media;
        string path = dialog.FileName;
        double zoom = Zoom.Value, x = Horizontal.Value, y = Vertical.Value;
        SetWorking(true);
        ImageStatus.Text = "Preparing payload…";
        try
        {
            LcdPayload payload = await Task.Run(() =>
            {
                var prepared = LcdMediaEncoder.Prepare(current, zoom, x, y);
                LcdMediaEncoder.SaveArchive(path, prepared);
                return prepared;
            });
            string timing = payload.DelayMs == 0 ? "" :
                $" · {payload.FrameCount} frames at {payload.DelayMs} ms" +
                (payload.ExactTiming ? "" : " (timing approximated)");
            ImageStatus.Text = $"Exported {payload.Data.Length:N0} bytes · {payload.Pages:N0} pages{timing}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException)
        {
            ImageStatus.Text = $"Could not export the payload. {error.Message}";
        }
        finally { SetWorking(false); }
    }

    private async void UploadClick(object sender, RoutedEventArgs e)
    {
        if (media == null || working) return;
        var current = media;
        double zoom = Zoom.Value, x = Horizontal.Value, y = Vertical.Value;
        SetWorking(true);
        ImageStatus.Text = "Preparing upload…";
        LcdPayload payload;
        try
        {
            payload = await Task.Run(() => LcdMediaEncoder.PrepareUpload(current, zoom, x, y));
            GifUpload.Validate(payload);
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or ArgumentException)
        {
            ImageStatus.Text = $"Could not prepare the upload. {error.Message}";
            SetWorking(false);
            return;
        }

        string timing = payload.VisibleFrames == 1 ? "a still image"
            : $"{payload.VisibleFrames} frames at {payload.DelayMs} ms" + (payload.ExactTiming ? "" : " (timing approximated)");
        var answer = MessageBox.Show(Window.GetWindow(this),
            $"Upload {timing} to the graphics card LCD?\n\n" +
            $"{payload.Data.Length:N0} bytes in {payload.Pages:N0} pages.\n\n" +
            "This permanently replaces the animation stored in the panel's inactive GIF bank and saves the panel's " +
            "LCD settings. The panel then shows the upload in GIF mode.\n\n" +
            "Keep the PC awake and leave OpenRGB stopped until the upload finishes. It cannot be cancelled once started.",
            "Upload to LCD", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK)
        {
            ImageStatus.Text = "Upload cancelled. Nothing was sent to the panel.";
            SetWorking(false);
            return;
        }

        Uploading = true;
        bool succeeded = false;
        SetUploadStatus("Checking the panel…");
        ShowUploadProgress(true);
        var progress = new Progress<(int Page, int Pages)>(p =>
        {
            SetUploadStatus($"Uploading page {p.Page:N0} of {p.Pages:N0}…");
            if (p.Pages > 0)
            {
                UploadProgress.Maximum = p.Pages;
                UploadProgress.Value = Math.Clamp(p.Page, 0, p.Pages);
                UploadPercent.Text = $"{(int)(100L * UploadProgress.Value / p.Pages)}%";
            }
        });
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            GifUploadResult result = await Task.Run(() => WindowsPanel.Upload(payload, progress));
            clock.Stop();
            succeeded = true;
            ImageStatus.Text = $"Uploaded {result.Pages:N0} pages ({payload.Data.Length:N0} bytes) in " +
                $"{clock.Elapsed.TotalSeconds:N1} s · playing from GIF bank {result.Bank}";
        }
        catch (GifUploadException error) when (error.PanelMayExpectData)
        {
            ImageStatus.Text = $"{error.Message} The panel may still be waiting for image data. " +
                "Send no other LCD commands until it restarts: put the PC to sleep and wake it.";
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException
            or System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            ImageStatus.Text = $"Upload not started or not confirmed. {error.Message}";
        }
        finally
        {
            Uploading = false;
            closeNote = null;
            ShowUploadProgress(false);
            SetWorking(false);
            UploadFinished?.Invoke(this, succeeded);
        }
    }

    /// <summary>
    /// Shows why the window did not close, in the upload's status line. The note stays after each progress update
    /// until the upload ends.
    /// </summary>
    internal void ShowCloseBlocked(string message)
    {
        if (!Uploading || closeNote != null) return;
        closeNote = message;
        ImageStatus.Text = $"{ImageStatus.Text} {message}";
        LiveRegion.Announce(ImageStatus);
    }

    private void SetUploadStatus(string text) => ImageStatus.Text = closeNote == null ? text : $"{text} {closeNote}";

    // The progress card shows only while an upload runs; it starts empty until the first page is reported.
    private void ShowUploadProgress(bool show)
    {
        UploadProgress.Value = 0;
        UploadPercent.Text = "";
        UploadProgress.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetWorking(bool value)
    {
        working = value;
        PlaybackButton.IsEnabled = !value;
        RefreshButtons();
        ScheduleFrame();
    }

    private void RefreshButtons()
    {
        OpenButton.IsEnabled = !working;
        ExportButton.IsEnabled = CropControls.IsEnabled = !working && media != null;
        UploadButton.IsEnabled = UploadCheck.CanUpload(working, media != null, checking, estimate);
    }

    // Estimates the upload for the current crop. Only the newest check may publish its result, so a slow
    // earlier check can never enable or disable Upload for a crop that is no longer showing.
    private async void StartUploadCheck(int delayMs)
    {
        int generation = ++checkGeneration;
        var current = media;
        double zoom = Zoom.Value, x = Horizontal.Value, y = Vertical.Value;
        estimate = null;
        checking = true;
        CheckStrip.Tag = null;
        CheckText.Text = "Checking upload size…";
        RefreshButtons();

        UploadEstimate result;
        string failure = null;
        try
        {
            result = await Task.Run(async () =>
            {
                if (delayMs > 0) await Task.Delay(delayMs);
                return generation != Volatile.Read(ref checkGeneration) ? null : UploadCheck.Evaluate(current, zoom, x, y);
            });
        }
        catch (Exception error)
        {
            // An unexpected failure of the check itself, not a verdict on the size.
            failure = error.Message;
            result = new UploadEstimate(false, error.Message, 0, 0, 0, 0, TimeSpan.Zero);
        }
        if (generation != checkGeneration || result == null) return;

        estimate = result;
        checking = false;
        if (result.Fits)
        {
            string frames = result.VisibleFrames == 1 ? "still image" : $"{result.VisibleFrames} frames at {result.DelayMs} ms";
            int seconds = Math.Max(1, (int)Math.Round(result.Duration.TotalSeconds));
            CheckText.Text = $"Fits · {result.Bytes:N0} bytes · {frames} · about {seconds} s to upload";
        }
        else
            CheckText.Text = failure != null
                ? $"Could not check upload size: {failure}"
                : $"Too large to upload: {result.Reason}";
        CheckStrip.Tag = result.Fits ? "Fits" : "Problem";
        LiveRegion.Announce(CheckText);
        RefreshButtons();
    }

    private void ScheduleFrame()
    {
        playback.Stop();
        if (!playing || working || !IsVisible) return;

        playback.Interval = TimeSpan.FromMilliseconds(media.Frames[index].DelayMs);
        playback.Start();
    }

    private void Advance(object sender, EventArgs e)
    {
        if (index + 1 < media.Frames.Count)
            index++;
        else if (media.Repeats == null || completedRepeats < media.Repeats.Value)
        {
            if (media.Repeats.HasValue)
                completedRepeats++;
            index = 0;
        }
        else
        {
            finished = true;
            playing = false;
            PlaybackButton.Content = "Replay";
            playback.Stop();
            return;
        }

        RenderCurrentFrame();
        ScheduleFrame();
    }

    private void PlaybackClick(object sender, RoutedEventArgs e)
    {
        if (finished)
        {
            index = completedRepeats = 0;
            finished = false;
            RenderCurrentFrame();
        }
        playing = !playing;
        PlaybackButton.Content = playing ? "Pause" : "Play";
        ScheduleFrame();
    }

    private void CropChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        RenderCurrentFrame();
        if (media != null) StartUploadCheck(400);
    }

    private void RenderCurrentFrame()
    {
        if (media != null)
            PreviewImage.Source = ImageRaster.Render(media.Frames[index].Image, Zoom.Value, Horizontal.Value, Vertical.Value);
    }

    private void ResetClick(object sender, RoutedEventArgs e) => ResetCrop();

    private void ResetCrop()
    {
        Zoom.Value = 1;
        Horizontal.Value = .5;
        Vertical.Value = .5;
    }
}

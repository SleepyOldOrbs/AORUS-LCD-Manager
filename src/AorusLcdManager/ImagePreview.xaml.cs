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

    private async Task ImportAsync(string path)
    {
        if (working) return;
        SetWorking(true);
        ImageStatus.Text = "Opening image…";
        try
        {
            PreviewMedia loaded = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                return PreviewMedia.Load(stream);
            });

            // Render before replacing the current image so decode errors preserve the prior preview.
            var first = loaded.Frames[0].Image;
            PreviewImage.Source = ImageRaster.Render(first, 1, .5, .5);
            media = null;
            ResetCrop();
            media = loaded;
            sourceName = Path.GetFileNameWithoutExtension(path);
            index = completedRepeats = 0;
            finished = false;
            playing = loaded.Frames.Count > 1;
            string details = $"{Path.GetFileName(path)}  ·  {first.PixelWidth} × {first.PixelHeight}";
            FileDetails.Text = playing ? $"{details}  ·  {loaded.Frames.Count} frames" : details;
            DropHint.Visibility = Visibility.Collapsed;
            PlaybackButton.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
            PlaybackButton.Content = "Pause";
            ImageStatus.Text = playing ? "Preview uses the GIF’s frame delays" : "Preview on this PC";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or InvalidDataException or FormatException or NotSupportedException or ArgumentException
            or System.Runtime.InteropServices.COMException)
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

    private void SetWorking(bool value)
    {
        working = value;
        OpenButton.IsEnabled = !value;
        ExportButton.IsEnabled = CropControls.IsEnabled = !value && media != null;
        PlaybackButton.IsEnabled = !value;
        ScheduleFrame();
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

    private void CropChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => RenderCurrentFrame();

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

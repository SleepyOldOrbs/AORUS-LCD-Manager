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
    private bool importing;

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
        e.Effects = !importing && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 }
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
        if (importing) return;
        importing = true;
        OpenButton.IsEnabled = false;
        playback.Stop();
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
            index = completedRepeats = 0;
            finished = false;
            playing = loaded.Frames.Count > 1;
            string details = $"{Path.GetFileName(path)}  ·  {first.PixelWidth} × {first.PixelHeight}";
            FileDetails.Text = playing ? $"{details}  ·  {loaded.Frames.Count} frames" : details;
            DropHint.Visibility = Visibility.Collapsed;
            CropControls.IsEnabled = true;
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
            importing = false;
            OpenButton.IsEnabled = true;
            ScheduleFrame();
        }
    }

    private void ScheduleFrame()
    {
        playback.Stop();
        if (!playing || importing || !IsVisible) return;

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

using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

public partial class ImagePreview : UserControl
{
    private BitmapSource source;
    private bool importing;

    public ImagePreview() => InitializeComponent();

    private async void OpenClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open an image for the LCD",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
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
        ImageStatus.Text = "Opening image…";
        try
        {
            BitmapSource loaded = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                return ImageRaster.Load(stream);
            });

            // Render before replacing the current image so decode errors preserve the prior preview.
            PreviewImage.Source = ImageRaster.Render(loaded, 1, .5, .5);
            source = null;
            ResetCrop();
            source = loaded;
            FileDetails.Text = $"{Path.GetFileName(path)}  ·  {source.PixelWidth} × {source.PixelHeight}";
            DropHint.Visibility = Visibility.Collapsed;
            CropControls.IsEnabled = true;
            ImageStatus.Text = "Preview on this PC";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            ImageStatus.Text = $"Could not open the image. {error.Message}";
        }
        finally
        {
            importing = false;
            OpenButton.IsEnabled = true;
        }
    }

    private void CropChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (source != null)
            PreviewImage.Source = ImageRaster.Render(source, Zoom.Value, Horizontal.Value, Vertical.Value);
    }

    private void ResetClick(object sender, RoutedEventArgs e) => ResetCrop();

    private void ResetCrop()
    {
        Zoom.Value = 1;
        Horizontal.Value = .5;
        Vertical.Value = .5;
    }
}

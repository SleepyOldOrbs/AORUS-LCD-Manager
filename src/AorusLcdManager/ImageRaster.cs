using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AorusLcdManager;

internal static class ImageRaster
{
    internal const int Width = 320;
    internal const int Height = 170;

    internal static BitmapSource Load(Stream stream)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder or BmpBitmapDecoder) || decoder.Frames.Count != 1)
            throw new InvalidDataException("Choose a single PNG, JPEG or BMP image.");

        BitmapFrame frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 32_000_000)
            throw new InvalidDataException("This preview supports images up to 32 megapixels.");

        ushort orientation = 1;
        if (decoder is JpegBitmapDecoder && frame.Metadata is BitmapMetadata metadata &&
            metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort tag)
            orientation = tag;

        // Copy pixels while the file is open. The frozen bitmap can be used on the UI thread.
        var pixels = new WriteableBitmap(frame);
        pixels.Freeze();
        return Orient(pixels, orientation);
    }

    internal static BitmapSource Orient(BitmapSource source, ushort orientation)
    {
        Matrix matrix = orientation switch
        {
            2 => new(-1, 0, 0, 1, 0, 0),
            3 => new(-1, 0, 0, -1, 0, 0),
            4 => new(1, 0, 0, -1, 0, 0),
            5 => new(0, 1, 1, 0, 0, 0),
            6 => new(0, 1, -1, 0, 0, 0),
            7 => new(0, -1, -1, 0, 0, 0),
            8 => new(0, -1, 1, 0, 0, 0),
            _ => Matrix.Identity,
        };
        if (matrix.IsIdentity)
            return source;

        var oriented = new TransformedBitmap(source, new MatrixTransform(matrix));
        oriented.Freeze();
        return oriented;
    }

    internal static BitmapSource Render(BitmapSource source, double zoom, double x, double y)
    {
        double panelAspect = (double)Width / Height;
        double sourceAspect = (double)source.PixelWidth / source.PixelHeight;
        double cropWidth = Math.Min(1, panelAspect / sourceAspect) / zoom;
        double cropHeight = Math.Min(1, sourceAspect / panelAspect) / zoom;

        var brush = new ImageBrush(source)
        {
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect((1 - cropWidth) * x, (1 - cropHeight) * y, cropWidth, cropHeight),
            Stretch = Stretch.Fill,
        };

        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        var area = new Rect(0, 0, Width, Height);
        using (DrawingContext graphics = drawing.RenderOpen())
        {
            graphics.DrawRectangle(Brushes.Black, null, area);
            graphics.DrawRectangle(brush, null, area);
        }

        var raster = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        raster.Render(drawing);
        raster.Freeze();
        return raster;
    }
}

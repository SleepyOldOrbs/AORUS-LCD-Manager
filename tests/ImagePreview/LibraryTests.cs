using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AorusLcdManager;

internal static class LibraryTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "aorus-library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckStarter();
            CheckScan(Path.Combine(root, "pics"));
            CheckSettings(root);
        }
        finally { Directory.Delete(root, true); }
    }

    private static void CheckStarter()
    {
        var items = LibraryCatalog.Starter();
        ImagePreviewTests.Check(items.Count == 7 && items.All(i => i.Error == null && i.Source == LibrarySource.Starter),
            "starter lists seven usable items");
        ImagePreviewTests.Check(items.Select(i => i.Name).SequenceEqual(
            ["Plasma", "Aurora", "Starfield", "Synthwave grid", "Rain", "Embers", "Stickman"]), "starter names and order");
        foreach (var item in items)
            ImagePreviewTests.Check(LibraryCatalog.Load(item).Frames.Count > 1, "starter loads " + item.Name);
    }

    private static void CheckScan(string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        byte[] pixels = new byte[4 * 4 * 4];
        BitmapSource bitmap = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, pixels, 16);
        void Write(string path, BitmapEncoder encoder)
        {
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path);
            encoder.Save(file);
        }
        Write(Path.Combine(folder, "b.gif"), new GifBitmapEncoder());
        Write(Path.Combine(folder, "A.PNG"), new PngBitmapEncoder());
        Write(Path.Combine(folder, "sub", "c.png"), new PngBitmapEncoder());
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "hello");
        File.WriteAllBytes(Path.Combine(folder, "broken.gif"), new Random(1).GetItems<byte>(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, 200));

        FolderScan scan = LibraryCatalog.ScanFolder(folder);
        ImagePreviewTests.Check(scan.Found && scan.Folder == folder, "scan finds folder");
        ImagePreviewTests.Check(scan.Items.Select(i => i.Name).SequenceEqual(["A.PNG", "b.gif", "broken.gif"]),
            "scan filters and sorts: " + string.Join(",", scan.Items.Select(i => i.Name)));
        ImagePreviewTests.Check(scan.Items.All(i => i.Source == LibrarySource.Folder && Path.IsPathRooted(i.Location)), "folder items carry paths");
        ImagePreviewTests.Check(scan.Items[0].Error == null && scan.Items[1].Error == null && scan.Items[2].Error != null,
            "only the broken file has an error");
        using (Stream stream = LibraryCatalog.Open(scan.Items[0]))
            ImagePreviewTests.Check(PreviewMedia.Load(stream).Frames.Count == 1, "open folder item");

        FolderScan missing = LibraryCatalog.ScanFolder(Path.Combine(folder, "nope"));
        ImagePreviewTests.Check(!missing.Found && missing.Items.Count == 0, "missing folder");
    }

    private static void CheckSettings(string root)
    {
        string path = Path.Combine(root, "cfg", "settings.json");
        new AppSettings { LibraryFolder = @"C:\Some\Folder" }.Save(path);
        ImagePreviewTests.Check(AppSettings.Load(path).LibraryFolder == @"C:\Some\Folder", "settings round trip");
        ImagePreviewTests.Check(AppSettings.Load(Path.Combine(root, "none.json")).LibraryFolder == null, "missing settings");
        File.WriteAllText(path, "{ not json");
        ImagePreviewTests.Check(AppSettings.Load(path).LibraryFolder == null, "corrupt settings");
    }
}

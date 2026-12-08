using System.IO;
using System.Runtime.InteropServices;

namespace AorusLcdManager;

internal enum LibrarySource { Starter, Folder }

/// <summary>Location is the resource name for starter items and the full path for folder items; Error is null when usable.</summary>
internal sealed record LibraryItem(string Name, LibrarySource Source, string Location, string Error);

internal sealed record FolderScan(string Folder, bool Found, IReadOnlyList<LibraryItem> Items);

internal static class LibraryCatalog
{
    private static readonly (string Name, string Resource)[] StarterSet =
    [
        ("Plasma", "Starter/plasma.gif"),
        ("Aurora", "Starter/aurora.gif"),
        ("Starfield", "Starter/starfield.gif"),
        ("Synthwave grid", "Starter/synthwave-grid.gif"),
        ("Rain", "Starter/rain.gif"),
        ("Embers", "Starter/embers.gif"),
        ("Stickman", "Starter/stickman.gif"),
    ];

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

    internal static IReadOnlyList<LibraryItem> Starter() =>
        StarterSet.Select(s => new LibraryItem(s.Name, LibrarySource.Starter, s.Resource, null)).ToArray();

    internal static FolderScan ScanFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return new FolderScan(folder, false, []);
        string[] files;
        try { files = Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly).ToArray(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new FolderScan(folder, false, []);
        }

        var items = new List<LibraryItem>();
        foreach (string file in files.Where(f => Extensions.Contains(Path.GetExtension(f)))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(file);
            items.Add(new LibraryItem(name, LibrarySource.Folder, file, Problem(() => File.OpenRead(file))));
        }

        return new FolderScan(folder, true, items);
    }

    /// <summary>Why the media can't be previewed, or null when it loads. Decode failures never escape.</summary>
    internal static string Problem(Func<Stream> open)
    {
        try
        {
            using Stream stream = open();
            PreviewMedia.Load(stream);
            return null;
        }
        catch (Exception error) when (IsDecodeFailure(error))
        {
            return error.Message;
        }
    }

    /// <summary>
    /// Exceptions that mean a file can't be read or decoded. WIC raises OverflowException ("image data generated an
    /// overflow") and InvalidOperationException on some corrupt files.
    /// </summary>
    internal static bool IsDecodeFailure(Exception error) => error is IOException or UnauthorizedAccessException
        or InvalidDataException or FormatException or NotSupportedException or ArgumentException
        or InvalidOperationException or OverflowException or COMException;

    internal static Stream Open(LibraryItem item) => item.Source == LibrarySource.Starter
        ? typeof(LibraryCatalog).Assembly.GetManifestResourceStream(item.Location)
            ?? throw new InvalidDataException("Missing starter resource " + item.Location)
        : File.OpenRead(item.Location);

    internal static PreviewMedia Load(LibraryItem item)
    {
        using Stream stream = Open(item);
        return PreviewMedia.Load(stream);
    }
}

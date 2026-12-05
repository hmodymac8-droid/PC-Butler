// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCButler.Core;
using PCButler.Core.Photos;

namespace PCButler.Photos;

/// <summary>
/// Photo Finder's photos on Windows: the folders it looks in (Pictures, Desktop and Downloads at
/// first, the user changes the list), their photos found, read the right way up through Windows'
/// own decoders (WIC) at most 1280 px, where they were taken, and small pictures for the grid.
/// </summary>
public static class WindowsPhotos
{
    public static readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".webp", ".heic", ".heif", ".tif", ".tiff",
    };

    /// <summary>%LOCALAPPDATA%\PCButler\photos, or "photos" in the data folder when PCBUTLER_DATA points elsewhere.</summary>
    public static string DataFolder =>
        Environment.GetEnvironmentVariable("PCBUTLER_DATA") is { Length: > 0 }
            ? Path.Combine(AppInfo.DataDir, "photos")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCButler", "photos");

    private static string FoldersFile => Path.Combine(DataFolder, "folders.json");

    public static bool IsPhoto(string path) => Extensions.Contains(Path.GetExtension(path));

    // --- the folders looked in ---

    public static List<string> Folders()
    {
        try
        {
            if (File.Exists(FoldersFile) && JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FoldersFile)) is { } saved)
                return saved;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warning($"Photo Finder: could not read the folders: {error.Message}");
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var list = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(home, "Downloads"),
        };
        if (Environment.GetEnvironmentVariable("OneDrive") is { Length: > 0 } oneDrive)
            list.Add(Path.Combine(oneDrive, "Pictures"));
        return [.. list.Where(folder => folder.Length > 0 && Directory.Exists(folder)).Distinct(Keys)];
    }

    public static void SaveFolders(List<string> folders)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            SafeFile.WriteAllText(FoldersFile, JsonSerializer.Serialize(folders));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Photo Finder: could not save the folders: {error.Message}");
        }
    }

    /// <summary>Every photo in the folders (and their subfolders), each once; hidden and system folders are skipped.</summary>
    public static List<PhotoItem> List(IEnumerable<string> folders, CancellationToken cancel)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
            ReturnSpecialDirectories = false,
        };
        var seen = new Dictionary<string, PhotoItem>(Keys);
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
                continue;
            try
            {
                foreach (var info in new DirectoryInfo(folder).EnumerateFiles("*", options))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!IsPhoto(info.Name) || info.Length < 2048)
                        continue;
                    var changed = info.LastWriteTimeUtc;
                    seen.TryAdd(info.FullName, new PhotoItem(info.FullName, changed.Ticks ^ info.Length,
                                                             new DateTimeOffset(changed).ToUnixTimeMilliseconds()));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Photo Finder: could not list {folder}: {error.Message}");
            }
        }
        return [.. seen.Values];
    }

    // --- reading ---

    /// <summary>A photo for analysis: at most 1280 px, the right way up, with where it was taken. Null when Windows can't read it.</summary>
    public static PhotoSource? Read(PhotoItem item)
    {
        var picture = Load(item.Key, PhotoAnalyzer.MaxSide, out var lat, out var lon);
        if (picture is null)
            return null;
        var converted = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var (w, h) = (converted.PixelWidth, converted.PixelHeight);
        var pixels = new int[w * h];
        converted.CopyPixels(pixels, w * 4, 0);
        return new PhotoSource(new PhotoPixels(w, h, pixels), lat, lon);
    }

    /// <summary>A small picture for the grid (the longest side about <paramref name="side"/> px), frozen, or null.</summary>
    public static BitmapSource? Thumbnail(string path, int side) => Load(path, side, out _, out _);

    /// <summary>The photo at full size for the large view, or null.</summary>
    public static BitmapSource? Full(string path, int side = 2400) => Load(path, side, out _, out _);

    /// <summary>
    /// Decode a picture at most <paramref name="side"/> px on its longest side (JPEGs are scaled
    /// while they are decoded, which is fast), turned as its EXIF orientation says. Frozen.
    /// </summary>
    private static BitmapSource? Load(string path, int side, out double lat, out double lon)
    {
        lat = lon = double.NaN;
        try
        {
            byte[] bytes;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (file.Length > 200L * 1024 * 1024)
                    return null;
                bytes = new byte[file.Length];
                file.ReadExactly(bytes);
            }
            int width, height, orientation = 1;
            using (var stream = new MemoryStream(bytes, writable: false))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                width = frame.PixelWidth;
                height = frame.PixelHeight;
                if (frame.Metadata is BitmapMetadata metadata)
                {
                    orientation = Number(Query(metadata, "System.Photo.Orientation")) is { } turned ? (int)turned : 1;
                    (lat, lon) = Place(metadata);
                }
            }
            if (width <= 0 || height <= 0)
                return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = new MemoryStream(bytes, writable: false);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (Math.Max(width, height) > side)
            {
                if (width >= height)
                    image.DecodePixelWidth = side;
                else
                    image.DecodePixelHeight = side;
            }
            image.EndInit();
            BitmapSource result = image;
            // DecodePixelWidth keeps the proportions, but a decoder may round: never more than side.
            if (Math.Max(result.PixelWidth, result.PixelHeight) > side)
            {
                var factor = (double)side / Math.Max(result.PixelWidth, result.PixelHeight);
                result = new TransformedBitmap(result, new ScaleTransform(factor, factor));
            }
            result = Orient(result, orientation);
            result.Freeze();
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
                                          or InvalidOperationException or ArgumentException or OverflowException
                                          or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>Turned and flipped as EXIF orientation 1 to 8 says.</summary>
    private static BitmapSource Orient(BitmapSource source, int orientation)
    {
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new RotateTransform(90), new ScaleTransform(-1, 1) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new RotateTransform(270), new ScaleTransform(-1, 1) } },
            8 => new RotateTransform(270),
            _ => null,
        };
        return transform is null ? source : new TransformedBitmap(source, transform);
    }

    private static object? Query(BitmapMetadata metadata, string name)
    {
        try
        {
            return metadata.GetQuery(name);
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException
                                          or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static double? Number(object? value) => value switch
    {
        ushort u => u,
        short s => s,
        uint ui => ui,
        int i => i,
        byte b => b,
        double d => d,
        _ => null,
    };

    /// <summary>Where the photo was taken, from its EXIF GPS (degrees, minutes, seconds and N/S, E/W); NaN when it doesn't say.</summary>
    private static (double Lat, double Lon) Place(BitmapMetadata metadata)
    {
        static double Degrees(object? value) => value switch
        {
            double[] { Length: >= 3 } dms => dms[0] + dms[1] / 60 + dms[2] / 3600,
            double[] { Length: > 0 } d => d[0],
            double d => d,
            _ => double.NaN,
        };
        var lat = Degrees(Query(metadata, "System.GPS.Latitude"));
        var lon = Degrees(Query(metadata, "System.GPS.Longitude"));
        if (Query(metadata, "System.GPS.LatitudeRef") is string north && north.StartsWith('S'))
            lat = -lat;
        if (Query(metadata, "System.GPS.LongitudeRef") is string east && east.StartsWith('W'))
            lon = -lon;
        return PhotoSearch.IsPlace(lat, lon) ? (lat, lon) : (double.NaN, double.NaN);
    }
}

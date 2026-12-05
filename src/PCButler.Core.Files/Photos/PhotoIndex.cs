// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.Text;

namespace PCButler.Core.Photos;

/// <summary>
/// One photo in Photo Finder's index. Key: the full path on Windows, the MediaStore id on Android.
/// Scene: the scene's print kept in 8 bits (each number times 127 / the largest), with its length;
/// null for a picture that could not be read (it is tried again once it changes).
/// </summary>
public sealed class PhotoEntry
{
    public required string Key { get; init; }
    /// <summary>When the file last changed (the platform's own number): a different one means analyse again.</summary>
    public long Modified { get; init; }
    /// <summary>When the photo was taken (or else added), in Unix milliseconds; 0 when unknown.</summary>
    public long Taken { get; init; }
    public sbyte[]? Scene { get; init; }
    public float SceneLength { get; init; }
    public double Lat { get; init; } = double.NaN;
    public double Lon { get; init; } = double.NaN;
    public PhotoFace[] Faces { get; init; } = [];

    public bool HasPlace => !double.IsNaN(Lat) && !double.IsNaN(Lon);
    public bool Failed => Scene is null;

    /// <summary>The scene's print back as numbers of length 1, to search with.</summary>
    public float[]? SceneVector()
    {
        if (Scene is not { } scene || SceneLength <= 0)
            return null;
        var vector = new float[scene.Length];
        for (var i = 0; i < scene.Length; i++)
            vector[i] = scene[i] / SceneLength;
        return vector;
    }

    /// <summary>The scene's print in 8 bits, as Photo Finder keeps it.</summary>
    public static (sbyte[] Bytes, float Length) Pack(float[] scene)
    {
        var most = 0f;
        foreach (var x in scene)
            most = MathF.Max(most, MathF.Abs(x));
        var factor = most > 0 ? 127f / most : 0f;
        var bytes = new sbyte[scene.Length];
        double sum = 0;
        for (var i = 0; i < scene.Length; i++)
        {
            bytes[i] = (sbyte)Math.Clamp((int)MathF.Round(scene[i] * factor), -127, 127);
            sum += bytes[i] * bytes[i];
        }
        return (bytes, (float)Math.Sqrt(sum));
    }

    public static float LengthOf(sbyte[] bytes)
    {
        long sum = 0;
        foreach (var b in bytes)
            sum += b * b;
        return (float)Math.Sqrt(sum);
    }
}

/// <summary>
/// Photo Finder's index on disk: a log of records, each photo added or changed appended at the
/// end, a removed one marked, so a crash loses at most the record being written (a torn record at
/// the end is cut off when loading). Rewritten without the stale records once they are many.
/// Everything is kept in memory too: a brute-force search over 30 000 photos takes milliseconds.
/// Also keeps the photos the user moved or copied ("handled"), which searches can hide.
/// </summary>
public sealed class PhotoIndex : IDisposable
{
    /// <summary>Raise this whenever the way prints are made changes: the index is then built anew (the handled list stays).</summary>
    public const int FormatVersion = 1;

    private const string Magic = "PCBPHOTO";
    private const byte KindPhoto = 1, KindRemoved = 2, KindFailed = 3;

    private readonly string file;
    private readonly string handledFile;
    private readonly Dictionary<string, PhotoEntry> entries;
    private readonly HashSet<string> handled;
    private readonly object gate = new();
    private FileStream? log;
    private BinaryWriter? writer;
    private int stale;
    private long lastFlush;

    public PhotoIndex(string folder, StringComparer keys)
    {
        Directory.CreateDirectory(folder);
        file = Path.Combine(folder, "photos.idx");
        handledFile = Path.Combine(folder, "handled.txt");
        entries = new Dictionary<string, PhotoEntry>(keys);
        handled = new HashSet<string>(keys);
        Load();
        try
        {
            foreach (var line in File.ReadAllLines(handledFile))
                if (line.Length > 0)
                    handled.Add(line);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    public int Count
    {
        get
        {
            lock (gate)
                return entries.Count;
        }
    }

    /// <summary>The photos analysed so far (a copy, safe to search while indexing goes on).</summary>
    public List<PhotoEntry> All()
    {
        lock (gate)
            return [.. entries.Values];
    }

    public PhotoEntry? Get(string key)
    {
        lock (gate)
            return entries.GetValueOrDefault(key);
    }

    /// <summary>(key, modified) of every photo in the index, failed ones too.</summary>
    public Dictionary<string, long> Known(StringComparer keys)
    {
        lock (gate)
            return entries.Values.ToDictionary(entry => entry.Key, entry => entry.Modified, keys);
    }

    public void Put(PhotoEntry entry)
    {
        lock (gate)
        {
            if (entries.ContainsKey(entry.Key))
                stale++;
            entries[entry.Key] = entry;
            Append(entry.Failed ? KindFailed : KindPhoto, entry);
        }
    }

    public void Remove(IEnumerable<string> keys)
    {
        lock (gate)
        {
            foreach (var key in keys)
                if (entries.Remove(key))
                {
                    stale += 2;
                    Append(KindRemoved, new PhotoEntry { Key = key });
                }
            Flush(force: true);
        }
    }

    /// <summary>Write what is waiting to the disk (also done by itself every couple of seconds while adding).</summary>
    public void Flush(bool force = false)
    {
        lock (gate)
        {
            if (writer is null)
                return;
            if (!force && Environment.TickCount64 - lastFlush < 2000)
                return;
            try
            {
                writer.Flush();
                log!.Flush();
            }
            catch (IOException error)
            {
                Log.Warning($"Photo Finder: could not save the index: {error.Message}");
            }
            lastFlush = Environment.TickCount64;
        }
    }

    /// <summary>Rewrite the file without stale records, when they are more than a third of it.</summary>
    public void CompactIfNeeded()
    {
        lock (gate)
        {
            if (stale < 200 || stale < entries.Count / 3)
                return;
            Rewrite();
        }
    }

    // --- photos moved or copied ---

    public int HandledCount
    {
        get
        {
            lock (gate)
                return handled.Count;
        }
    }

    public bool IsHandled(string key)
    {
        lock (gate)
            return handled.Contains(key);
    }

    public void MarkHandled(IEnumerable<string> keys)
    {
        lock (gate)
        {
            var added = keys.Where(handled.Add).ToList();
            if (added.Count == 0)
                return;
            try
            {
                File.AppendAllLines(handledFile, added);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Photo Finder: could not save the moved photos: {error.Message}");
            }
        }
    }

    public void ClearHandled()
    {
        lock (gate)
        {
            handled.Clear();
            try
            {
                File.Delete(handledFile);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    // --- the file ---

    private void Load()
    {
        if (!File.Exists(file))
        {
            Rewrite();
            return;
        }
        long good = 0;
        var fresh = false;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            if (stream.Length < Magic.Length + 4 || Encoding.ASCII.GetString(reader.ReadBytes(Magic.Length)) != Magic || reader.ReadInt32() != FormatVersion)
            {
                fresh = true;
            }
            else
            {
                good = stream.Position;
                while (stream.Position < stream.Length)
                {
                    var kind = reader.ReadByte();
                    var entry = Read(reader, kind);
                    if (kind == KindRemoved)
                    {
                        entries.Remove(entry.Key);
                        stale += 2;
                    }
                    else
                    {
                        if (entries.ContainsKey(entry.Key))
                            stale++;
                        entries[entry.Key] = entry;
                    }
                    good = stream.Position;
                }
            }
        }
        catch (Exception error) when (error is EndOfStreamException or IOException or InvalidDataException or ArgumentException or DecoderFallbackException)
        {
            Log.Warning($"Photo Finder: the index ended in a broken record, kept up to byte {good}: {error.Message}");
        }
        if (fresh)
        {
            Log.Info("Photo Finder: the index was made by another version; building it anew.");
            entries.Clear();
            Rewrite();
            return;
        }
        try
        {
            log = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
            if (log.Length > good)
                log.SetLength(good);
            log.Seek(0, SeekOrigin.End);
            writer = new BinaryWriter(log, Encoding.UTF8, leaveOpen: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Photo Finder: could not open the index for writing: {error.Message}");
        }
    }

    private void Rewrite()
    {
        writer?.Dispose();
        log?.Dispose();
        writer = null;
        log = null;
        var temporary = file + ".new";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            using (var output = new BinaryWriter(stream, Encoding.UTF8))
            {
                output.Write(Encoding.ASCII.GetBytes(Magic));
                output.Write(FormatVersion);
                foreach (var entry in entries.Values)
                    Write(output, entry.Failed ? KindFailed : KindPhoto, entry);
            }
            File.Move(temporary, file, overwrite: true);
            stale = 0;
            log = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
            log.Seek(0, SeekOrigin.End);
            writer = new BinaryWriter(log, Encoding.UTF8, leaveOpen: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Photo Finder: could not write the index: {error.Message}");
        }
    }

    private void Append(byte kind, PhotoEntry entry)
    {
        if (writer is null)
            return;
        try
        {
            Write(writer, kind, entry);
        }
        catch (IOException error)
        {
            Log.Warning($"Photo Finder: could not save a photo to the index: {error.Message}");
        }
        Flush();
    }

    private static void Write(BinaryWriter output, byte kind, PhotoEntry entry)
    {
        output.Write(kind);
        output.Write(entry.Key);
        output.Write(entry.Modified);
        if (kind == KindRemoved)
            return;
        output.Write(entry.Taken);
        if (kind == KindFailed)
            return;
        output.Write(entry.Lat);
        output.Write(entry.Lon);
        var scene = entry.Scene!;
        output.Write((ushort)scene.Length);
        output.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(scene.AsSpan()));
        output.Write((byte)Math.Min(entry.Faces.Length, 255));
        foreach (var face in entry.Faces.Take(255))
        {
            output.Write(face.L);
            output.Write(face.T);
            output.Write(face.R);
            output.Write(face.B);
            output.Write((byte)face.Print.Length);
            foreach (var x in face.Print)
                output.Write(x);
        }
    }

    private static PhotoEntry Read(BinaryReader input, byte kind)
    {
        if (kind is not (KindPhoto or KindRemoved or KindFailed))
            throw new InvalidDataException($"unknown record {kind}");
        var key = input.ReadString();
        var modified = input.ReadInt64();
        if (kind == KindRemoved)
            return new PhotoEntry { Key = key, Modified = modified };
        var taken = input.ReadInt64();
        if (kind == KindFailed)
            return new PhotoEntry { Key = key, Modified = modified, Taken = taken };
        var lat = input.ReadDouble();
        var lon = input.ReadDouble();
        var length = input.ReadUInt16();
        var bytes = input.ReadBytes(length);
        if (bytes.Length != length)
            throw new EndOfStreamException();
        var scene = new sbyte[length];
        Buffer.BlockCopy(bytes, 0, scene, 0, length);
        var count = input.ReadByte();
        var faces = new PhotoFace[count];
        for (var i = 0; i < count; i++)
        {
            float l = input.ReadSingle(), t = input.ReadSingle(), r = input.ReadSingle(), b = input.ReadSingle();
            var print = new float[input.ReadByte()];
            for (var j = 0; j < print.Length; j++)
                print[j] = input.ReadSingle();
            faces[i] = new PhotoFace(l, t, r, b, print);
        }
        return new PhotoEntry
        {
            Key = key, Modified = modified, Taken = taken, Lat = lat, Lon = lon, Scene = scene, SceneLength = PhotoEntry.LengthOf(scene), Faces = faces,
        };
    }

    public void Dispose()
    {
        lock (gate)
        {
            Flush(force: true);
            writer?.Dispose();
            log?.Dispose();
            writer = null;
            log = null;
        }
    }
}

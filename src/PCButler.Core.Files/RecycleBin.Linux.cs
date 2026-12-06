// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !WINDOWS
using System.Globalization;
using System.Text;

namespace PCButler.Core;

/// <summary>
/// Linux: the desktop's Trash, as the freedesktop.org Trash specification describes it, so files
/// PC Butler throws away show up in the file manager's Trash and can be restored from there too.
/// The home trash is ~/.local/share/Trash; a file on another drive goes to that drive's
/// .Trash-&lt;uid&gt; folder, since moving it home would copy it. Each file gets a .trashinfo
/// record of where it was and when it went.
/// </summary>
public static partial class RecycleBin
{
    private static string HomeTrash =>
        Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data
            ? data : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "Trash");

    private static string UserId
    {
        get
        {
            try
            {
                // /proc/self/status has "Uid:	1000	1000	1000	1000".
                foreach (var line in File.ReadLines("/proc/self/status"))
                    if (line.StartsWith("Uid:", StringComparison.Ordinal))
                        return line.Split((char[])['\t', ' '], StringSplitOptions.RemoveEmptyEntries)[1];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
            return "1000";
        }
    }

    /// <summary>The mount point a path is on (the longest mount that contains it).</summary>
    private static string MountOf(string path)
    {
        var best = "/";
        try
        {
            foreach (var line in File.ReadLines("/proc/self/mounts"))
            {
                var parts = line.Split(' ');
                if (parts.Length < 2)
                    continue;
                var mount = parts[1].Replace("\\040", " ");
                if ((path == mount || path.StartsWith(mount.TrimEnd('/') + "/", StringComparison.Ordinal)) && mount.Length > best.Length)
                    best = mount;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        return best;
    }

    /// <summary>The trash folders to look in: the home one, then each drive's own.</summary>
    private static IEnumerable<(string Trash, string Top)> Trashes(string? forPath = null)
    {
        yield return (HomeTrash, "");
        var top = forPath is null ? null : MountOf(forPath);
        if (top is not null && top != "/")
        {
            yield return (Path.Combine(top, ".Trash-" + UserId), top);
            yield return (Path.Combine(top, ".Trash", UserId), top);
        }
    }

    private static string Encode(string path) =>
        string.Join("/", path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>Send a file or folder to the Trash (recoverable), not a permanent delete.</summary>
    public static void Send(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full) && !Directory.Exists(full))
            throw new IOException("it is not there");
        Exception? last = null;
        foreach (var (trash, top) in TrashesToUse(full))
        {
            try
            {
                var files = Directory.CreateDirectory(Path.Combine(trash, "files")).FullName;
                var info = Directory.CreateDirectory(Path.Combine(trash, "info")).FullName;
                var name = Path.GetFileName(full);
                var stem = name;
                // Reserve the name with the record first, as the specification asks, so two deletions can't take the same one.
                string record;
                for (var number = 1; ; number++)
                {
                    record = Path.Combine(info, stem + ".trashinfo");
                    try
                    {
                        using var stream = new FileStream(record, FileMode.CreateNew, FileAccess.Write);
                        var recorded = top.Length > 0 ? Path.GetRelativePath(top, full) : full;
                        var text = $"[Trash Info]\nPath={Encode(recorded)}\nDeletionDate={DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\n";
                        stream.Write(Encoding.UTF8.GetBytes(text));
                        break;
                    }
                    catch (IOException) when (File.Exists(record) && number < 10000)
                    {
                        stem = $"{Path.GetFileNameWithoutExtension(name)}.{number + 1}{Path.GetExtension(name)}";
                    }
                }
                var target = Path.Combine(files, stem);
                try
                {
                    if (Directory.Exists(full))
                        Directory.Move(full, target);
                    else
                        File.Move(full, target);
                    return;
                }
                catch
                {
                    File.Delete(record);
                    throw;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                last = error; // a different drive, or a trash folder that can't be made: try the next one
            }
        }
        throw new IOException("it could not be moved to the Trash" + (last is null ? "" : $" ({last.Message})"));
    }

    /// <summary>Where a path can go: the drive's own trash first when it is not on the home drive.</summary>
    private static IEnumerable<(string Trash, string Top)> TrashesToUse(string full)
    {
        var home = MountOf(HomeTrash.Length > 0 ? Path.GetDirectoryName(HomeTrash) ?? "/" : "/");
        var mine = MountOf(full);
        if (mine != home && mine != "/")
            return Trashes(full).Skip(1).Append((HomeTrash, ""));
        return [(HomeTrash, "")];
    }

    /// <summary>Bring back the most recently trashed file that used to be at <paramref name="original"/>.</summary>
    public static void Restore(string original)
    {
        var full = Path.GetFullPath(original);
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("a file with that name is already there");
        (DateTime When, string Record, string Content)? newest = null;
        foreach (var (trash, top) in Trashes(full))
        {
            string[] records;
            try
            {
                records = Directory.GetFiles(Path.Combine(trash, "info"), "*.trashinfo");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var record in records)
            {
                try
                {
                    string? recorded = null;
                    var when = DateTime.MinValue;
                    foreach (var line in File.ReadLines(record))
                    {
                        if (line.StartsWith("Path=", StringComparison.Ordinal))
                            recorded = Uri.UnescapeDataString(line[5..]);
                        else if (line.StartsWith("DeletionDate=", StringComparison.Ordinal))
                            DateTime.TryParse(line[13..], CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
                    }
                    if (recorded is null)
                        continue;
                    var where = recorded.StartsWith('/') ? recorded : Path.Combine(top, recorded);
                    if (where != full || (newest is not null && when <= newest.Value.When))
                        continue;
                    var content = Path.Combine(trash, "files", Path.GetFileNameWithoutExtension(record));
                    if (File.Exists(content) || Directory.Exists(content))
                        newest = (when, record, content);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        if (newest is null)
            throw new IOException("it is no longer in the Trash");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        if (Directory.Exists(newest.Value.Content))
            Directory.Move(newest.Value.Content, full);
        else
            File.Move(newest.Value.Content, full);
        try
        {
            File.Delete(newest.Value.Record);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
#endif

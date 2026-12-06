// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
namespace PCButler.Core.Photos;

/// <summary>One photo found: how alike it is (0 to 1), or how far away in metres for a place search, and the face that matched.</summary>
public sealed record PhotoHit(PhotoEntry Entry, float Score, int Face = -1);

/// <summary>What a search looks for.</summary>
public enum PhotoMode { Scene, Place, Person }

/// <summary>
/// Photo Finder's searches, brute force over the index in memory (milliseconds for tens of
/// thousands of photos). Results come most alike first; the page's slider decides where they stop.
/// The defaults and slider ranges are the owner's measurements (PhotoFinder-features.md).
/// </summary>
public static class PhotoSearch
{
    /// <summary>Scenes: the same place scores ~0.77 (95 % above 0.555), the same kind of place ~0.20, another kind ~0.03.</summary>
    public const float SceneDefault = 0.55f, SceneMin = 0.25f, SceneMax = 0.98f;

    /// <summary>Faces: the same person 0.56 to 0.77; different people average 0.01, 99 % below 0.25, at most 0.43.</summary>
    public const float FaceDefault = 0.45f, FaceMin = 0.20f, FaceMax = 0.90f;

    /// <summary>Places, in metres.</summary>
    public const float PlaceDefault = 200f, PlaceMin = 20f, PlaceMax = 5000f;

    /// <summary>The most extra examples "This is them" and "Not them" keep.</summary>
    public const int MaxRefs = 60, MaxNegatives = 200;

    /// <summary>Photos whose scene looks like this one (a print of length 1), from SceneMin up.</summary>
    public static List<PhotoHit> Scene(IReadOnlyList<PhotoEntry> photos, float[] query)
    {
        var scores = new float[photos.Count];
        Parallel.For(0, photos.Count, i =>
        {
            var entry = photos[i];
            if (entry.Scene is not { } scene || entry.SceneLength <= 0 || scene.Length != query.Length)
            {
                scores[i] = float.NegativeInfinity;
                return;
            }
            var dot = 0f;
            for (var j = 0; j < scene.Length; j++)
                dot += query[j] * scene[j];
            scores[i] = dot / entry.SceneLength;
        });
        return Ranked(photos, scores, SceneMin);
    }

    /// <summary>Photos taken within PlaceMax metres of a spot, nearest first (Score is metres).</summary>
    public static List<PhotoHit> Place(IReadOnlyList<PhotoEntry> photos, double lat, double lon)
    {
        var hits = new List<PhotoHit>();
        foreach (var entry in photos)
        {
            if (!entry.HasPlace)
                continue;
            var metres = (float)Distance(lat, lon, entry.Lat, entry.Lon);
            if (metres <= PlaceMax)
                hits.Add(new PhotoHit(entry, metres));
        }
        hits.Sort((a, b) => a.Score.CompareTo(b.Score));
        return hits;
    }

    /// <summary>
    /// Photos of a person. Each face scores its best likeness to any reference; a face more like
    /// one of the "not them" examples than like the person is skipped. A photo scores its best face.
    /// </summary>
    public static List<PhotoHit> Person(IReadOnlyList<PhotoEntry> photos, IReadOnlyList<float[]> refs, IReadOnlyList<float[]> negatives)
    {
        var scores = new float[photos.Count];
        var best = new int[photos.Count];
        Parallel.For(0, photos.Count, i =>
        {
            scores[i] = float.NegativeInfinity;
            best[i] = -1;
            var faces = photos[i].Faces;
            for (var f = 0; f < faces.Length; f++)
            {
                var pos = Best(faces[f].Print, refs);
                if (negatives.Count > 0 && Best(faces[f].Print, negatives) >= pos)
                    continue;
                if (pos > scores[i])
                {
                    scores[i] = pos;
                    best[i] = f;
                }
            }
        });
        var hits = new List<PhotoHit>();
        for (var i = 0; i < photos.Count; i++)
            if (scores[i] >= FaceMin)
                hits.Add(new PhotoHit(photos[i], scores[i], best[i]));
        hits.Sort((a, b) => b.Score.CompareTo(a.Score));
        return hits;
    }

    /// <summary>The face in a photo most like the references (for "This is them" / "Not them"), or null.</summary>
    public static float[]? ClosestFace(PhotoEntry entry, IReadOnlyList<float[]> refs)
    {
        float[]? closest = null;
        var most = float.NegativeInfinity;
        foreach (var face in entry.Faces)
        {
            var score = Best(face.Print, refs);
            if (score > most)
            {
                most = score;
                closest = face.Print;
            }
        }
        return closest;
    }

    public static float Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            return float.NegativeInfinity;
        var dot = 0f;
        for (var i = 0; i < a.Length; i++)
            dot += a[i] * b[i];
        return dot;
    }

    private static float Best(float[] print, IReadOnlyList<float[]> refs)
    {
        var most = float.NegativeInfinity;
        foreach (var r in refs)
            most = MathF.Max(most, Cosine(print, r));
        return most;
    }

    private static List<PhotoHit> Ranked(IReadOnlyList<PhotoEntry> photos, float[] scores, float floor)
    {
        var hits = new List<PhotoHit>();
        for (var i = 0; i < photos.Count; i++)
            if (scores[i] >= floor)
                hits.Add(new PhotoHit(photos[i], scores[i]));
        hits.Sort((a, b) => b.Score.CompareTo(a.Score));
        return hits;
    }

    /// <summary>Haversine distance in metres.</summary>
    public static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        const double earth = 6371008.8;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * earth * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>A place worth searching around: (0, 0) and impossible numbers are not.</summary>
    public static bool IsPlace(double lat, double lon) =>
        !double.IsNaN(lat) && !double.IsNaN(lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 && !(lat == 0 && lon == 0);
}

/// <summary>A photo the platform found: its key, when it changed and when it was taken.</summary>
public sealed record PhotoItem(string Key, long Modified, long Taken);

/// <summary>A photo read by the platform for analysis: its pixels and where it was taken (NaN when unknown).</summary>
public sealed record PhotoSource(PhotoPixels Pixels, double Lat, double Lon);

/// <summary>
/// Brings the index up to date with the photos the platform lists: new and changed ones are
/// analysed by a few workers at once, gone ones removed. Saved as it goes, so stopping loses nothing.
/// </summary>
public sealed class PhotoIndexer(PhotoIndex index, PhotoAnalyzer analyzer, Func<PhotoItem, PhotoSource?> read, StringComparer keys)
{
    /// <summary>The photos still to analyse: new or changed since they were last seen.</summary>
    public List<PhotoItem> Pending(IReadOnlyList<PhotoItem> current)
    {
        var known = index.Known(keys);
        return [.. current.Where(item => !known.TryGetValue(item.Key, out var modified) || modified != item.Modified)];
    }

    /// <summary>Remove from the index what is no longer there. Returns how many went.</summary>
    public int RemoveGone(IReadOnlyList<PhotoItem> current)
    {
        var here = new HashSet<string>(current.Select(item => item.Key), keys);
        var gone = index.Known(keys).Keys.Where(key => !here.Contains(key)).ToList();
        if (gone.Count > 0)
            index.Remove(gone);
        return gone.Count;
    }

    /// <summary>
    /// Analyse the pending photos, each worker on a thread of its own. progress gets (done, total)
    /// now and then; onWorker runs first on each worker's thread (the phone lowers its priority
    /// there, so the screen stays smooth while it indexes).
    /// </summary>
    public async Task Run(IReadOnlyList<PhotoItem> pending, int workers, CancellationToken cancel, Action<int, int>? progress = null, Action? onWorker = null)
    {
        var done = 0;
        var next = -1;
        progress?.Invoke(0, pending.Count);
        void Work()
        {
            onWorker?.Invoke();
            while (!cancel.IsCancellationRequested)
            {
                var i = Interlocked.Increment(ref next);
                if (i >= pending.Count)
                    return;
                var item = pending[i];
                index.Put(Analyse(item));
                var now = Interlocked.Increment(ref done);
                progress?.Invoke(now, pending.Count);
            }
        }
        try
        {
            await Task.WhenAll(Enumerable.Range(0, Math.Max(1, workers))
                                           .Select(_ => Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
        }
        finally
        {
            index.Flush(force: true);
            index.CompactIfNeeded();
        }
    }

    /// <summary>One photo read and analysed; a photo that can't be read is kept as failed so it isn't tried again until it changes.</summary>
    public PhotoEntry Analyse(PhotoItem item)
    {
        try
        {
            if (read(item) is { } source)
            {
                var features = analyzer.Analyze(source.Pixels);
                var (scene, length) = PhotoEntry.Pack(features.Scene);
                var place = PhotoSearch.IsPlace(source.Lat, source.Lon);
                return new PhotoEntry
                {
                    Key = item.Key, Modified = item.Modified, Taken = item.Taken, Scene = scene, SceneLength = length,
                    Lat = place ? source.Lat : double.NaN, Lon = place ? source.Lon : double.NaN, Faces = features.Faces,
                };
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Seldom("photo-analyse", TimeSpan.FromMinutes(5), $"Photo Finder: could not analyse {item.Key}: {error.Message}");
        }
        return new PhotoEntry { Key = item.Key, Modified = item.Modified, Taken = item.Taken };
    }
}

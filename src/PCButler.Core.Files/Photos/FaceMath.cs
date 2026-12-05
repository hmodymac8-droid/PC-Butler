// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
namespace PCButler.Core.Photos;

/// <summary>
/// Photo Finder's face math, with no platform code: RetinaFace's anchors decoded and thinned
/// (NMS), the quality check, the five-point similarity alignment and the bilinear warp to the
/// 112×112 crop MobileFaceNet takes. A line-for-line port of the owner's tested Kotlin
/// (PhotoFinder's FaceMath.kt), whose numbers were checked against the Python reference.
/// </summary>
public static class FaceMath
{
    public const int Det = 640;
    public const int Crop = 112;

    /// <summary>
    /// ArcFace's reference points in a 112×112 crop, in IMAGE order: the eye on the image's left,
    /// the eye on the image's right, the nose tip, the mouth corner on the image's left, the one on
    /// its right. RetinaFace gives its points in that same order. Swapping the eyes once made every
    /// two people look ~80 % alike, so never reorder these.
    /// </summary>
    public static readonly float[] Template =
    [
        38.2946f, 51.6963f, 73.5318f, 51.5014f, 56.0252f, 71.7366f, 41.5493f, 92.3655f, 70.7299f, 92.2041f,
    ];

    private static float[]? priors;

    /// <summary>RetinaFace's priors: (cx, cy, size), normalized, 16 800 of them for a 640×640 input.</summary>
    public static float[] Priors => priors ??= MakePriors();

    private static float[] MakePriors()
    {
        int[][] mins = [[16, 32], [64, 128], [256, 512]];
        int[] steps = [8, 16, 32];
        var list = new List<float>(16800 * 3);
        for (var k = 0; k < 3; k++)
        {
            var cells = Det / steps[k];
            for (var i = 0; i < cells; i++)
                for (var j = 0; j < cells; j++)
                    foreach (var m in mins[k])
                    {
                        list.Add((j + 0.5f) * steps[k] / Det);
                        list.Add((i + 0.5f) * steps[k] / Det);
                        list.Add((float)m / Det);
                    }
        }
        return [.. list];
    }

    /// <summary>A face found, in the source image's pixels. Lm: five (x, y) pairs, in image order.</summary>
    public sealed record Detection(float L, float T, float R, float B, float Score, float[] Lm);

    /// <summary>
    /// Turn the detector's raw outputs into faces.
    /// </summary>
    /// <param name="loc">[16800×4] box regressions.</param>
    /// <param name="conf">[16800×2] scores after softmax (column 1 = a face).</param>
    /// <param name="land">[16800×10] landmark regressions.</param>
    /// <param name="scale">Detector-input pixels per source pixel: 640 / the longest side.</param>
    public static List<Detection> Decode(float[] loc, float[] conf, float[] land, float scale, float threshold = 0.7f, float nmsIou = 0.4f)
    {
        var p = Priors;
        var n = p.Length / 3;
        var candidates = new List<int>();
        for (var k = 0; k < n; k++)
            if (conf[k * 2 + 1] > threshold)
                candidates.Add(k);
        // Highest score first; a stable sort, like Kotlin's sortByDescending.
        candidates = [.. candidates.OrderByDescending(k => conf[k * 2 + 1])];
        var result = new List<Detection>();
        var k2 = Det / scale;
        foreach (var k in candidates)
        {
            float pcx = p[k * 3], pcy = p[k * 3 + 1], ps = p[k * 3 + 2];
            var cx = pcx + loc[k * 4] * 0.1f * ps;
            var cy = pcy + loc[k * 4 + 1] * 0.1f * ps;
            var w = ps * MathF.Exp(loc[k * 4 + 2] * 0.2f);
            var h = ps * MathF.Exp(loc[k * 4 + 3] * 0.2f);
            var lm = new float[10];
            for (var i = 0; i < 10; i++)
                lm[i] = ((i % 2 == 0 ? pcx : pcy) + land[k * 10 + i] * 0.1f * ps) * k2;
            var d = new Detection((cx - w / 2) * k2, (cy - h / 2) * k2, (cx + w / 2) * k2, (cy + h / 2) * k2, conf[k * 2 + 1], lm);
            if (result.Any(kept => Iou(kept, d) > nmsIou))
                continue;
            result.Add(d);
        }
        return result;
    }

    private static float Iou(Detection a, Detection b)
    {
        var iw = MathF.Max(0f, MathF.Min(a.R, b.R) - MathF.Max(a.L, b.L));
        var ih = MathF.Max(0f, MathF.Min(a.B, b.B) - MathF.Max(a.T, b.T));
        var i = iw * ih;
        return i / ((a.R - a.L) * (a.B - a.T) + (b.R - b.L) * (b.B - b.T) - i + 1e-9f);
    }

    /// <summary>
    /// Is this face usable for recognition? Tiny, unsure and strongly turned faces give
    /// unreliable prints and false matches, so they are left out. Measured on a 1280-px image.
    /// </summary>
    public static bool IsGood(Detection d)
    {
        if (d.Score < 0.85f)
            return false;
        var lm = d.Lm;
        var eyeDist = Hypot(lm[2] - lm[0], lm[3] - lm[1]);
        if (eyeDist < 16f)
            return false;
        // Left and right in image space: a face upright within about ±60°.
        if (lm[2] - lm[0] < eyeDist * 0.5f)
            return false;
        // Turned sideways: the nose must lie between the eyes.
        var rel = (lm[4] - lm[0]) / (lm[2] - lm[0]);
        if (rel < 0.15f || rel > 0.85f)
            return false;
        // The mouth below the eyes.
        var eyeY = (lm[1] + lm[3]) / 2;
        var mouthY = (lm[7] + lm[9]) / 2;
        return mouthY - eyeY >= eyeDist * 0.5f;
    }

    /// <summary>
    /// The least-squares similarity transform taking src points to dst points: [a, b, tx, ty]
    /// with x' = a·x − b·y + tx and y' = b·x + a·y + ty.
    /// </summary>
    public static float[] Similarity(float[] src, float[] dst)
    {
        var k = src.Length / 2;
        float msx = 0, msy = 0, mdx = 0, mdy = 0;
        for (var i = 0; i < k; i++)
        {
            msx += src[2 * i];
            msy += src[2 * i + 1];
            mdx += dst[2 * i];
            mdy += dst[2 * i + 1];
        }
        msx /= k;
        msy /= k;
        mdx /= k;
        mdy /= k;
        float na = 0, nb = 0, den = 0;
        for (var i = 0; i < k; i++)
        {
            var px = src[2 * i] - msx;
            var py = src[2 * i + 1] - msy;
            var qx = dst[2 * i] - mdx;
            var qy = dst[2 * i + 1] - mdy;
            na += px * qx + py * qy;
            nb += px * qy - py * qx;
            den += px * px + py * py;
        }
        if (den <= 0f)
            den = 1f;
        var a = na / den;
        var b = nb / den;
        return [a, b, mdx - (a * msx - b * msy), mdy - (b * msx + a * msy)];
    }

    /// <summary>The mean distance, in crop pixels, between the aligned points and the template. Large means a bad fit.</summary>
    public static float AlignError(float[] lm, float[] t)
    {
        var e = 0f;
        for (var i = 0; i < 5; i++)
        {
            var x = lm[2 * i];
            var y = lm[2 * i + 1];
            var xx = t[0] * x - t[1] * y + t[2];
            var yy = t[1] * x + t[0] * y + t[3];
            e += Hypot(xx - Template[2 * i], yy - Template[2 * i + 1]);
        }
        return e / 5;
    }

    /// <summary>
    /// Warp ARGB pixels (w×h) into a 112×112 aligned face, written as NCHW RGB floats in [0, 1].
    /// The inverse transform with bilinear sampling (pixel centres), black outside the image.
    /// </summary>
    public static void WarpToNchw(int[] src, int w, int h, float[] t, float[] output, int offset = 0)
    {
        float a = t[0], b = t[1], tx = t[2], ty = t[3];
        var det = a * a + b * b;
        var ia = a / det;
        var ib = b / det;
        const int plane = Crop * Crop;
        for (var y = 0; y < Crop; y++)
            for (var x = 0; x < Crop; x++)
            {
                var ox = x + 0.5f - tx;
                var oy = y + 0.5f - ty;
                // The inverse of [[a, −b], [b, a]] is (1/det)·[[a, b], [−b, a]].
                var sx = ia * ox + ib * oy - 0.5f;
                var sy = -ib * ox + ia * oy - 0.5f;
                float r = 0, g = 0, bl = 0;
                var x0 = (int)MathF.Floor(sx);
                var y0 = (int)MathF.Floor(sy);
                var fx = sx - x0;
                var fy = sy - y0;
                for (var dy = 0; dy <= 1; dy++)
                    for (var dx = 0; dx <= 1; dx++)
                    {
                        var xx = x0 + dx;
                        var yy = y0 + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h)
                            continue;
                        var weight = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy);
                        var p = src[yy * w + xx];
                        r += weight * ((p >> 16) & 0xFF);
                        g += weight * ((p >> 8) & 0xFF);
                        bl += weight * (p & 0xFF);
                    }
                var o = offset + y * Crop + x;
                output[o] = r / 255f;
                output[plane + o] = g / 255f;
                output[2 * plane + o] = bl / 255f;
            }
    }

    private static float Hypot(float x, float y) => MathF.Sqrt(x * x + y * y);
}

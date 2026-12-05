// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
namespace PCButler.Core.Photos;

/// <summary>
/// The three models Photo Finder runs, the same files on every platform (Windows runs them with
/// ONNX Runtime, Android with TensorFlow Lite). Calls may come from several threads at once.
/// </summary>
public interface IPhotoModels
{
    /// <summary>MobileNetV3 (large): NHWC [1, 224, 224, 3] RGB in [0, 1] → [1280], not yet normalized.</summary>
    float[] Scene(float[] input);

    /// <summary>
    /// RetinaFace: NHWC [1, 640, 640, 3] RGB in [0, 1] → box regressions [16800×4], scores after
    /// softmax [16800×2] and landmark regressions [16800×10]. Null when faces can't be found here.
    /// </summary>
    (float[] Loc, float[] Conf, float[] Land)? Detect(float[] input);

    /// <summary>MobileFaceNet: two aligned faces, each NCHW [1, 3, 112, 112] RGB in [0, 1] → [2×128], not yet normalized.</summary>
    float[] Faces(float[] first, float[] second);
}

/// <summary>A picture's pixels, already turned the right way up (EXIF orientation), at most <see cref="PhotoAnalyzer.MaxSide"/> on its longest side.</summary>
public sealed record PhotoPixels(int Width, int Height, int[] Argb);

/// <summary>A face in a photo: its box as parts of the photo's width and height (0 to 1), and its print (128 numbers, length 1).</summary>
public sealed record PhotoFace(float L, float T, float R, float B, float[] Print);

/// <summary>What Photo Finder keeps of a photo: the look of the scene (1280 numbers, length 1) and its faces.</summary>
public sealed record PhotoFeatures(float[] Scene, PhotoFace[] Faces);

/// <summary>
/// Turns a picture into what Photo Finder searches by: the scene's print from MobileNetV3, and
/// for each good face, RetinaFace's box and five points, the face aligned to ArcFace's template
/// and its print from MobileFaceNet. Every number here was measured by the owner on the same
/// models (PhotoFinder-features.md); don't change them without measuring again, and raise
/// <see cref="PhotoIndex.FormatVersion"/> when anything here changes, so old prints are made anew.
/// </summary>
public sealed class PhotoAnalyzer(IPhotoModels models)
{
    /// <summary>Pictures are analysed at this size (the longest side); the face checks are measured on it.</summary>
    public const int MaxSide = 1280;

    public const int SceneSize = 224;
    public const int SceneLength = 1280;
    public const int PrintLength = 128;

    /// <summary>The worst mean distance from the template, in crop pixels, still accepted.</summary>
    public const float MaxAlignError = 8f;

    public PhotoFeatures Analyze(PhotoPixels pixels) => new(SceneOf(pixels), FacesOf(pixels));

    /// <summary>The scene's print: the whole picture squeezed to 224×224 (nothing cut off), normalized to length 1.</summary>
    public float[] SceneOf(PhotoPixels pixels)
    {
        var small = Resize(pixels.Argb, pixels.Width, pixels.Height, SceneSize, SceneSize);
        var input = new float[SceneSize * SceneSize * 3];
        for (var i = 0; i < small.Length; i++)
        {
            var p = small[i];
            input[i * 3] = ((p >> 16) & 0xFF) / 255f;
            input[i * 3 + 1] = ((p >> 8) & 0xFF) / 255f;
            input[i * 3 + 2] = (p & 0xFF) / 255f;
        }
        return Normalized(models.Scene(input));
    }

    /// <summary>The good faces in the picture with their prints; none when the face models are not there.</summary>
    public PhotoFace[] FacesOf(PhotoPixels pixels)
    {
        var (w, h) = (pixels.Width, pixels.Height);
        // Letterbox: scaled so the longest side is 640, at the top left, the rest black.
        var scale = (float)FaceMath.Det / Math.Max(w, h);
        var sw = Math.Clamp((int)MathF.Round(w * scale), 1, FaceMath.Det);
        var sh = Math.Clamp((int)MathF.Round(h * scale), 1, FaceMath.Det);
        var small = Resize(pixels.Argb, w, h, sw, sh);
        var input = new float[FaceMath.Det * FaceMath.Det * 3];
        for (var y = 0; y < sh; y++)
            for (var x = 0; x < sw; x++)
            {
                var p = small[y * sw + x];
                var o = (y * FaceMath.Det + x) * 3;
                input[o] = ((p >> 16) & 0xFF) / 255f;
                input[o + 1] = ((p >> 8) & 0xFF) / 255f;
                input[o + 2] = (p & 0xFF) / 255f;
            }
        if (models.Detect(input) is not { } raw)
            return [];
        var good = new List<(FaceMath.Detection Face, float[] Crop)>();
        foreach (var face in FaceMath.Decode(raw.Loc, raw.Conf, raw.Land, scale))
        {
            if (!FaceMath.IsGood(face))
                continue;
            var t = FaceMath.Similarity(face.Lm, FaceMath.Template);
            if (FaceMath.AlignError(face.Lm, t) > MaxAlignError)
                continue;
            var crop = new float[3 * FaceMath.Crop * FaceMath.Crop];
            FaceMath.WarpToNchw(pixels.Argb, w, h, t, crop);
            good.Add((face, crop));
        }
        var faces = new List<PhotoFace>(good.Count);
        // MobileFaceNet takes two faces a call; an odd one out is sent twice.
        for (var i = 0; i < good.Count; i += 2)
        {
            var first = good[i];
            var second = i + 1 < good.Count ? good[i + 1] : first;
            var prints = models.Faces(first.Crop, second.Crop);
            faces.Add(Face(first.Face, prints.AsSpan(0, PrintLength), w, h));
            if (i + 1 < good.Count)
                faces.Add(Face(second.Face, prints.AsSpan(PrintLength, PrintLength), w, h));
        }
        return [.. faces];
    }

    private static PhotoFace Face(FaceMath.Detection d, ReadOnlySpan<float> print, int w, int h) =>
        new(Math.Clamp(d.L / w, 0, 1), Math.Clamp(d.T / h, 0, 1), Math.Clamp(d.R / w, 0, 1), Math.Clamp(d.B / h, 0, 1), Normalized(print.ToArray()));

    public static float[] Normalized(float[] v)
    {
        double sum = 0;
        foreach (var x in v)
            sum += x * x;
        var length = (float)Math.Sqrt(sum);
        if (length > 0)
            for (var i = 0; i < v.Length; i++)
                v[i] /= length;
        return v;
    }

    /// <summary>
    /// ARGB pixels resized: each output pixel is the average of the source area it covers when
    /// shrinking (no aliasing), and bilinear when growing.
    /// </summary>
    public static int[] Resize(int[] src, int w, int h, int dw, int dh)
    {
        if (dw == w && dh == h)
            return src;
        var output = new int[dw * dh];
        var sx = (double)w / dw;
        var sy = (double)h / dh;
        if (sx >= 1 && sy >= 1)
        {
            for (var y = 0; y < dh; y++)
            {
                var y0 = y * sy;
                var y1 = y0 + sy;
                for (var x = 0; x < dw; x++)
                {
                    var x0 = x * sx;
                    var x1 = x0 + sx;
                    double r = 0, g = 0, b = 0, total = 0;
                    for (var yy = (int)y0; yy < Math.Min(h, (int)Math.Ceiling(y1)); yy++)
                    {
                        var wy = Math.Min(yy + 1, y1) - Math.Max(yy, y0);
                        if (wy <= 0)
                            continue;
                        var row = yy * w;
                        for (var xx = (int)x0; xx < Math.Min(w, (int)Math.Ceiling(x1)); xx++)
                        {
                            var wx = Math.Min(xx + 1, x1) - Math.Max(xx, x0);
                            if (wx <= 0)
                                continue;
                            var weight = wx * wy;
                            var p = src[row + xx];
                            r += weight * ((p >> 16) & 0xFF);
                            g += weight * ((p >> 8) & 0xFF);
                            b += weight * (p & 0xFF);
                            total += weight;
                        }
                    }
                    if (total <= 0)
                        total = 1;
                    output[y * dw + x] = unchecked((int)0xFF000000) | ((int)(r / total + 0.5) << 16) | ((int)(g / total + 0.5) << 8) | (int)(b / total + 0.5);
                }
            }
            return output;
        }
        for (var y = 0; y < dh; y++)
        {
            var fy = Math.Clamp((y + 0.5) * sy - 0.5, 0, h - 1);
            var y0 = (int)fy;
            var y1 = Math.Min(y0 + 1, h - 1);
            var ay = fy - y0;
            for (var x = 0; x < dw; x++)
            {
                var fx = Math.Clamp((x + 0.5) * sx - 0.5, 0, w - 1);
                var x0 = (int)fx;
                var x1 = Math.Min(x0 + 1, w - 1);
                var ax = fx - x0;
                int p00 = src[y0 * w + x0], p01 = src[y0 * w + x1], p10 = src[y1 * w + x0], p11 = src[y1 * w + x1];
                int Mix(int shift)
                {
                    var top = ((p00 >> shift) & 0xFF) * (1 - ax) + ((p01 >> shift) & 0xFF) * ax;
                    var bottom = ((p10 >> shift) & 0xFF) * (1 - ax) + ((p11 >> shift) & 0xFF) * ax;
                    return (int)(top * (1 - ay) + bottom * ay + 0.5);
                }
                output[y * dw + x] = unchecked((int)0xFF000000) | (Mix(16) << 16) | (Mix(8) << 8) | Mix(0);
            }
        }
        return output;
    }
}

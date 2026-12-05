// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
using System.IO;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using PCButler.Core;
using PCButler.Core.Photos;

namespace PCButler.Photos;

/// <summary>
/// Photo Finder's three models on Windows, run by ONNX Runtime on the processor. They are the
/// phone app's TensorFlow Lite files converted to ONNX (tf2onnx, opset 17); on the same input the
/// two give the same numbers to within 0.00004. A session may be run from several threads at once.
/// </summary>
public sealed class OnnxPhotoModels : IPhotoModels, IDisposable
{
    private readonly InferenceSession scene;
    private readonly InferenceSession? detector;
    private readonly InferenceSession? embedder;

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "PhotoModels");

    /// <summary>False when the face models could not be loaded: photos are still indexed, without faces.</summary>
    public bool HasFaces => detector is not null && embedder is not null;

    public OnnxPhotoModels()
    {
        scene = Open("scene.onnx");
        try
        {
            detector = Open("face_detector.onnx");
            embedder = Open("face_embedder.onnx");
        }
        catch (Exception error) when (error is OnnxRuntimeException or IOException)
        {
            Log.Warning($"Photo Finder: the face models could not be loaded, faces are left out: {error.Message}");
            detector?.Dispose();
            detector = null;
        }
    }

    private static InferenceSession Open(string name)
    {
        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            // A few photos are analysed at once; each run keeps to two threads so the PC stays responsive.
            IntraOpNumThreads = 2,
            InterOpNumThreads = 1,
        };
        return new InferenceSession(Path.Combine(Folder, name), options);
    }

    public float[] Scene(float[] input)
    {
        var tensor = new DenseTensor<float>(input, [1, PhotoAnalyzer.SceneSize, PhotoAnalyzer.SceneSize, 3]);
        using var results = scene.Run([NamedOnnxValue.CreateFromTensor(scene.InputMetadata.Keys.First(), tensor)]);
        return results.First().AsEnumerable<float>().ToArray();
    }

    public (float[] Loc, float[] Conf, float[] Land)? Detect(float[] input)
    {
        if (detector is null || embedder is null)
            return null;
        var tensor = new DenseTensor<float>(input, [1, FaceMath.Det, FaceMath.Det, 3]);
        using var results = detector.Run([NamedOnnxValue.CreateFromTensor(detector.InputMetadata.Keys.First(), tensor)]);
        // By name; in the file's order when the names differ.
        var list = results.ToList();
        float[] Output(string name, int fallback) =>
            (list.FirstOrDefault(result => result.Name == name) ?? list[fallback]).AsEnumerable<float>().ToArray();
        return (Output("bbox_regressions", 0), Output("classifications", 1), Output("landmark_regressions", 2));
    }

    public float[] Faces(float[] first, float[] second)
    {
        if (embedder is null)
            return new float[2 * PhotoAnalyzer.PrintLength];
        int[] shape = [1, 3, FaceMath.Crop, FaceMath.Crop];
        var names = embedder.InputMetadata.Keys.ToList();
        var a = names.Contains("img1") ? "img1" : names[0];
        var b = names.Contains("img2") ? "img2" : names[^1];
        using var results = embedder.Run([
            NamedOnnxValue.CreateFromTensor(a, new DenseTensor<float>(first, shape)),
            NamedOnnxValue.CreateFromTensor(b, new DenseTensor<float>(second, shape)),
        ]);
        return results.First().AsEnumerable<float>().ToArray();
    }

    public void Dispose()
    {
        scene.Dispose();
        detector?.Dispose();
        embedder?.Dispose();
    }
}

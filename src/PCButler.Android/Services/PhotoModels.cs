// SPDX-License-Identifier: LicenseRef-PCButler-Proprietary
// Copyright (c) 2026 hmodymac8-droid
#if !PLAY_STORE
using System.Runtime.InteropServices;
using Android.Runtime;
using Java.Nio;
using Xamarin.TensorFlow.Lite;
using PCButler.Core;
using PCButler.Core.Photos;

namespace PCButler.Android;

/// <summary>
/// Photo Finder's three models on the phone, run by TensorFlow Lite: the very files the owner
/// measured in the PhotoFinder app (assets/photofinder). An interpreter runs one call at a time,
/// so each is locked; its input and output buffers are kept and reused. When the face models
/// can't be loaded, photos are still indexed, without faces.
/// </summary>
public sealed class PhotoModels : IPhotoModels, IDisposable
{
    private sealed class Model : IDisposable
    {
        public readonly Interpreter Interpreter;
        public readonly object Gate = new();
        private readonly Dictionary<string, ByteBuffer> buffers = [];

        public Model(string asset, int threads)
        {
            using var stream = global::Android.App.Application.Context.Assets!.Open("photofinder/" + asset);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            var bytes = copy.ToArray();
            var model = ByteBuffer.AllocateDirect(bytes.Length)!.Order(ByteOrder.NativeOrder()!)!;
            model.Put(bytes);
            model.Rewind();
            var options = new Interpreter.Options();
            options.SetNumThreads(threads);
            Interpreter = new Interpreter(model, options);
        }

        /// <summary>A direct buffer of this many floats, made once per name.</summary>
        public ByteBuffer Buffer(string name, int floats)
        {
            if (!buffers.TryGetValue(name, out var buffer))
                buffers[name] = buffer = ByteBuffer.AllocateDirect(floats * 4)!.Order(ByteOrder.NativeOrder()!)!;
            buffer.Rewind();
            return buffer;
        }

        public void Dispose()
        {
            Interpreter.Close();
            foreach (var buffer in buffers.Values)
                buffer.Dispose();
        }
    }

    private const int DetAnchors = 16800;
    private readonly Model scene;
    private readonly Model? detector, embedder;

    public bool HasFaces => detector is not null && embedder is not null;

    public PhotoModels()
    {
        scene = new Model("image_embedder.tflite", 2);
        try
        {
            detector = new Model("face_detector.tflite", 2);
            embedder = new Model("face_embedder.tflite", 2);
        }
        catch (Exception error) when (error is Java.Lang.Exception or IOException or Java.Lang.Throwable)
        {
            Log.Warning($"Photo Finder: the face models could not be loaded, faces are left out: {error.Message}");
            detector?.Dispose();
            detector = null;
        }
    }

    private static void Write(ByteBuffer buffer, float[] values)
    {
        Marshal.Copy(values, 0, JNIEnv.GetDirectBufferAddress(buffer.Handle), values.Length);
        buffer.Rewind();
    }

    private static float[] Read(ByteBuffer buffer, int count)
    {
        var values = new float[count];
        Marshal.Copy(JNIEnv.GetDirectBufferAddress(buffer.Handle), values, 0, count);
        return values;
    }

    public float[] Scene(float[] input)
    {
        lock (scene.Gate)
        {
            var given = scene.Buffer("in", input.Length);
            Write(given, input);
            var output = scene.Buffer("out", PhotoAnalyzer.SceneLength);
            scene.Interpreter.Run(given, output);
            return Read(output, PhotoAnalyzer.SceneLength);
        }
    }

    public (float[] Loc, float[] Conf, float[] Land)? Detect(float[] input)
    {
        if (detector is null || embedder is null)
            return null;
        lock (detector.Gate)
        {
            var interpreter = detector.Interpreter;
            var given = detector.Buffer("in", input.Length);
            Write(given, input);
            // By name; in the file's order when a name is not found.
            int Index(string name, int fallback)
            {
                try
                {
                    return interpreter.GetOutputIndex(name);
                }
                catch (Java.Lang.IllegalArgumentException)
                {
                    return fallback;
                }
            }
            var loc = detector.Buffer("loc", DetAnchors * 4);
            var conf = detector.Buffer("conf", DetAnchors * 2);
            var land = detector.Buffer("land", DetAnchors * 10);
            var outputs = new Dictionary<Java.Lang.Integer, Java.Lang.Object>
            {
                [Java.Lang.Integer.ValueOf(Index("bbox_regressions", 0))] = loc,
                [Java.Lang.Integer.ValueOf(Index("classifications", 1))] = conf,
                [Java.Lang.Integer.ValueOf(Index("landmark_regressions", 2))] = land,
            };
            interpreter.RunForMultipleInputsOutputs([given], (IDictionary<Java.Lang.Integer, Java.Lang.Object>)outputs);
            return (Read(loc, DetAnchors * 4), Read(conf, DetAnchors * 2), Read(land, DetAnchors * 10));
        }
    }

    public float[] Faces(float[] first, float[] second)
    {
        if (embedder is null)
            return new float[2 * PhotoAnalyzer.PrintLength];
        lock (embedder.Gate)
        {
            var interpreter = embedder.Interpreter;
            int Input(string name, int fallback)
            {
                try
                {
                    return interpreter.GetInputIndex(name);
                }
                catch (Java.Lang.IllegalArgumentException)
                {
                    return fallback;
                }
            }
            var a = embedder.Buffer("a", first.Length);
            var b = embedder.Buffer("b", second.Length);
            Write(a, first);
            Write(b, second);
            var inputs = new Java.Lang.Object[2];
            inputs[Input("img1", 0)] = a;
            inputs[Input("img2", 1)] = b;
            var output = embedder.Buffer("out", 2 * PhotoAnalyzer.PrintLength);
            interpreter.RunForMultipleInputsOutputs(inputs, (IDictionary<Java.Lang.Integer, Java.Lang.Object>)new Dictionary<Java.Lang.Integer, Java.Lang.Object> { [Java.Lang.Integer.ValueOf(0)] = output });
            return Read(output, 2 * PhotoAnalyzer.PrintLength);
        }
    }

    public void Dispose()
    {
        scene.Dispose();
        detector?.Dispose();
        embedder?.Dispose();
    }
}
#endif

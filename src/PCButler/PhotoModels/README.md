# Photo Finder's models

The phone app runs the TensorFlow Lite files (`src/PCButler.Android/Platforms/Android/Assets/photofinder/`);
these are the same three files converted to ONNX for Windows with tf2onnx 1.17 (opset 17,
`python -m tf2onnx.convert --tflite <file> --output <file> --opset 17`). On the same random input
the two give the same numbers to within 0.00004.

| File | What | Source | Licence |
|---|---|---|---|
| `scene.onnx` | MobileNetV3 (large) image embedder: `[1,224,224,3]` RGB 0..1 → `[1,1280]` | MediaPipe `image_embedder/mobilenet_v3_large/float32/1` | Apache-2.0 |
| `face_detector.onnx` | RetinaFace: `[1,640,640,3]` RGB 0..1 → boxes, scores, five points per anchor (16 800) | Qualcomm AI Hub `mobile_facenet` v0.68.0 | Apache-2.0 |
| `face_embedder.onnx` | MobileFaceNet: two `[1,3,112,112]` RGB 0..1 faces → `[2,128]` | Qualcomm AI Hub `mobile_facenet` v0.68.0 | Apache-2.0 |

Changing a model, or anything in `PhotoAnalyzer` / `FaceMath`, means raising `PhotoIndex.FormatVersion`
so every photo is analysed again.

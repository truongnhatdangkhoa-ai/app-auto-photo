using System.Runtime.CompilerServices;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Tìm khuôn mặt bằng mô hình YuNet đóng gói sẵn trong app (0,2 MB, chạy trên máy, không cần mạng).</summary>
public static class FaceService
{
    static InferenceSession? _session;
    static bool _broken;
    static readonly object Gate = new();
    // kéo thanh trượt dựng lại cùng một ảnh nhiều lần: chỉ tìm mặt một lần cho mỗi ảnh
    static readonly ConditionalWeakTable<PixelImage, IReadOnlyList<FaceBox>> Cache = new();

    /// <summary>Trả về null nếu máy không chạy được mô hình; khi đó chế độ tự động vẫn chạy nhưng không làm đẹp mặt.</summary>
    public static IReadOnlyList<FaceBox>? Find(PixelImage img)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(img, out var known)) return known;
            if (_broken) return null;
            try
            {
                _session ??= Load();
                var data = FaceDecoder.ToTensor(img, out int w, out int h);
                var input = new DenseTensor<float>(data, new[] { 1, 3, FaceDecoder.ModelSize, FaceDecoder.ModelSize });
                using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor("input", input) });
                var byName = results.ToDictionary(r => r.Name, r => r.AsEnumerable<float>().ToArray());
                var faces = FaceDecoder.Decode(n => byName[n], w, h);
                Cache.AddOrUpdate(img, faces);
                return faces;
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or TypeInitializationException or EntryPointNotFoundException or IOException)
            {
                _broken = true;
                System.Diagnostics.Trace.WriteLine("Không chạy được mô hình tìm khuôn mặt: " + ex.Message);
                return null;
            }
        }
    }

    static InferenceSession Load()
    {
        using var s = typeof(FaceService).Assembly.GetManifestResourceStream("face_yunet.onnx") ?? throw new IOException("Thiếu mô hình khuôn mặt.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return new InferenceSession(ms.ToArray());
    }
}

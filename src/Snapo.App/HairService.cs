using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Làm gọn tóc rối: tách tóc bằng mô hình MediaPipe selfie multiclass (Apache-2.0) đóng gói sẵn, chạy trên máy, không cần mạng.</summary>
public static class HairService
{
    static InferenceSession? _session;
    static readonly object Gate = new();

    /// <summary>count: số người đã được làm gọn tóc (0 thì trả về chính ảnh vào).</summary>
    public static PixelImage Tidy(PixelImage img, out int count, IProgress<double>? progress, CancellationToken ct)
    {
        var faces = FaceService.Find(img) ?? throw new InvalidOperationException("máy này không chạy được phần tìm khuôn mặt.");
        lock (Gate) return HairTidy.Apply(img, faces, Parse, out count, progress, ct);
    }

    static float[] Parse(float[] rgb)
    {
        _session ??= Load();
        var input = new DenseTensor<float>(rgb, new[] { 1, HairTidy.ModelSize, HairTidy.ModelSize, 3 });
        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_session.InputMetadata.Keys.First(), input) });
        return results.First().AsEnumerable<float>().ToArray();
    }

    static InferenceSession Load()
    {
        using var s = typeof(HairService).Assembly.GetManifestResourceStream("selfie_multiclass.onnx") ?? throw new IOException("Thiếu mô hình tách tóc.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return new InferenceSession(ms.ToArray(), new SessionOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR });
    }
}

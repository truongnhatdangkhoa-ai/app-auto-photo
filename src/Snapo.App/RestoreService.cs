using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;

namespace Snapo.App;

/// <summary>
/// Làm nét ảnh mờ bằng mô hình Real-ESRGAN general x4v3 (BSD-3-Clause, 4,9 MB, đóng gói sẵn trong app).
/// Chạy trên máy, không cần mạng, ảnh không bị gửi đi đâu.
/// </summary>
public static class RestoreService
{
    static InferenceSession? _session;
    static readonly object Gate = new();

    /// <summary>Giới hạn điểm ảnh đưa vào mạng: điện thoại yếu hơn nên làm ở cỡ nhỏ hơn.</summary>
    static double MaxPixels => OperatingSystem.IsAndroid() ? 1_000_000 : 2_000_000;

    public static PixelImage Sharpen(PixelImage img, double blur, IProgress<double>? progress, CancellationToken ct)
    {
        lock (Gate)
        {
            _session ??= Load();
            return Restore.Run(img, (rgb, w, h) =>
            {
                var input = new DenseTensor<float>(rgb, new[] { 1, 3, h, w });
                using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor("input", input) });
                return results.First().AsTensor<float>() is DenseTensor<float> t ? t.Buffer.ToArray() : results.First().AsEnumerable<float>().ToArray();
            }, blur, MaxPixels, progress, ct);
        }
    }

    static InferenceSession Load()
    {
        using var s = typeof(RestoreService).Assembly.GetManifestResourceStream("realesr_general.onnx") ?? throw new IOException("Thiếu mô hình làm nét.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return new InferenceSession(ms.ToArray());
    }
}

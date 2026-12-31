using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>
/// Các mô hình AI cứu ảnh, đều chạy trên máy, ảnh không bị gửi đi đâu:
/// làm nét / phóng to (Real-ESRGAN general x4v3, BSD-3-Clause, đóng gói sẵn), phục hồi khuôn mặt (RestoreFormer++, Apache-2.0)
/// và khử nhòe rung tay (NAFNet GoPro, MIT). Hai mô hình sau nặng nên chỉ tải khi dùng lần đầu.
/// </summary>
public static class RestoreService
{
    static ModelManager _manager = new(ModelManager.DefaultDirectory);
    static InferenceSession? _sharp, _face, _motion;
    static readonly object Gate = new();

    public static ModelManager Manager => _manager;

    /// <summary>Đổi thư mục mô hình (dùng cho kiểm thử).</summary>
    public static void UseDirectory(string directory) { Release(); _manager = new ModelManager(directory); }

    // điện thoại yếu hơn nên làm ở cỡ nhỏ hơn
    static bool Small => OperatingSystem.IsAndroid();
    static double SharpPixels => Small ? 800_000 : 1_500_000;
    static double EnlargePixels => Small ? 1_500_000 : 4_000_000;
    static double MotionPixels => Small ? 700_000 : 2_000_000;
    /// <summary>Ảnh phóng to lớn nhất (điểm ảnh), để không hết bộ nhớ.</summary>
    public static double MaxOutput => Small ? 24_000_000 : 64_000_000;

    public static PixelImage Sharpen(PixelImage img, double blur, IProgress<double>? progress, CancellationToken ct)
    {
        lock (Gate) return Restore.Run(img, SharpNet(), blur, SharpPixels, progress, ct);
    }

    public static PixelImage Enlarge(PixelImage img, double factor, IProgress<double>? progress, CancellationToken ct)
    {
        lock (Gate) return Restore.Enlarge(img, SharpNet(), factor, MaxOutput, EnlargePixels, progress, ct);
    }

    /// <summary>Phục hồi các khuôn mặt nhỏ / mờ. count: số mặt đã xử lý (0 thì trả về chính ảnh vào). Cần tải mô hình trước.</summary>
    public static PixelImage RestoreFaces(PixelImage img, out int count, IProgress<double>? progress, CancellationToken ct)
    {
        var faces = FaceService.Find(img) ?? throw new InvalidOperationException("máy này không chạy được phần tìm khuôn mặt.");
        count = FaceRestore.Pick(faces, img.Width, img.Height).Count;
        if (count == 0) return img;
        lock (Gate)
        {
            _face ??= new InferenceSession(_manager.PathOf(ModelCatalog.FaceRestore), LowMemory());
            string output = _face.OutputMetadata.Keys.First();
            return FaceRestore.Apply(img, faces, t => Run(_face, t, FaceRestore.Size, FaceRestore.Size, output), progress, ct);
        }
    }

    /// <summary>Khử nhòe rung tay. Ảnh lớn phải thu nhỏ khi xử lý nên được làm nét tiếp để trở về cỡ gốc. Cần tải mô hình trước.</summary>
    public static PixelImage RemoveMotion(PixelImage img, IProgress<double>? progress, CancellationToken ct)
    {
        lock (Gate)
        {
            _motion ??= new InferenceSession(_manager.PathOf(ModelCatalog.MotionDeblur), LowMemory());
            bool twoSteps = (double)img.Width * img.Height > MotionPixels * 1.7;
            var first = twoSteps ? new Part(progress, 0, 0.6) : progress;
            var result = Restore.RemoveMotion(img, (t, w, h) => Run(_motion, t, w, h, null), MotionPixels, out double factor, first, ct);
            return twoSteps ? Restore.Run(result, SharpNet(), factor * 0.6, SharpPixels, new Part(progress, 0.6, 0.4), ct) : result;
        }
    }

    /// <summary>Trả lại bộ nhớ của hai mô hình nặng sau khi dùng xong.</summary>
    public static void Release()
    {
        lock (Gate) { _face?.Dispose(); _face = null; _motion?.Dispose(); _motion = null; }
    }

    static Restore.Upscaler SharpNet()
    {
        _sharp ??= Load();
        return (t, w, h) => Run(_sharp, t, w, h, null);
    }

    static float[] Run(InferenceSession session, float[] rgb, int w, int h, string? output)
    {
        var input = new DenseTensor<float>(rgb, new[] { 1, 3, h, w });
        var feed = new[] { NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(), input) };
        using var results = output == null ? session.Run(feed) : session.Run(feed, new[] { output });
        return results.First().AsTensor<float>() is DenseTensor<float> t ? t.Buffer.ToArray() : results.First().AsEnumerable<float>().ToArray();
    }

    static SessionOptions LowMemory() => new() { EnableCpuMemArena = false };

    static InferenceSession Load()
    {
        using var s = typeof(RestoreService).Assembly.GetManifestResourceStream("realesr_general.onnx") ?? throw new IOException("Thiếu mô hình làm nét.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return new InferenceSession(ms.ToArray());
    }

    /// <summary>Một chặng của thanh tiến độ chung.</summary>
    sealed class Part(IProgress<double>? to, double start, double length) : IProgress<double>
    {
        public void Report(double value) => to?.Report(start + length * value);
    }
}

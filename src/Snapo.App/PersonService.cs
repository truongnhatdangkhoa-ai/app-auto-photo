using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>
/// Nhận diện người trong ảnh bằng mô hình AI chạy ngay trên máy (u2net_human_seg, Apache-2.0, ONNX).
/// Mô hình (khoảng 176 MB) được tải một lần ở lần dùng đầu tiên rồi lưu lại; ảnh không bị gửi đi đâu cả.
/// </summary>
public static class PersonService
{
    static ModelManager _manager = new(ModelManager.DefaultDirectory);
    static readonly ModelInfo Info = ModelCatalog.HumanSeg;
    static InferenceSession? _session;
    static readonly object Gate = new();

    /// <summary>Đường dẫn file mô hình. Đặt lại để dùng thư mục khác (kiểm thử).</summary>
    public static string ModelPath
    {
        get => _manager.PathOf(Info);
        set { lock (Gate) { _session?.Dispose(); _session = null; } _manager = new ModelManager(Path.GetDirectoryName(value)!); }
    }

    public static ModelManager Manager => _manager;
    public static bool IsModelReady => _manager.IsReady(Info);

    /// <summary>Tải mô hình nếu chưa có (kiểm tra dung lượng + SHA-256). progress: 0..1.</summary>
    public static Task EnsureModelAsync(IProgress<double>? progress, CancellationToken ct) => _manager.EnsureAsync(Info, progress, ct);

    /// <summary>Xóa mô hình khỏi máy, trả về số byte đã giải phóng.</summary>
    public static long DeleteModel()
    {
        lock (Gate) { _session?.Dispose(); _session = null; }
        return _manager.Delete(Info);
    }

    /// <summary>Trả về mặt nạ "người" (cùng cỡ ảnh đưa vào, 255 = người) đã tách thành vùng liền nhau.</summary>
    public static AlphaMatte Segment(PixelImage img)
    {
        var tensor = Matting.ToTensor(img);
        int n = Matting.ModelSize;
        lock (Gate)
        {
            _session ??= new InferenceSession(ModelPath);
            var input = new DenseTensor<float>(tensor, new[] { 1, 3, n, n });
            string name = _session.InputMetadata.Keys.First();
            using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) });
            var first = results.First().AsEnumerable<float>().ToArray();
            if (first.Length != n * n) throw new InvalidOperationException("Mô hình trả về kết quả không đúng cỡ.");
            return Matting.FromModelOutput(first, n);
        }
    }

    /// <summary>Chạy mô hình rồi trả về mặt nạ nhị phân cùng cỡ ảnh.</summary>
    public static byte[] FindPeople(PixelImage img)
    {
        var matte = Segment(img);
        var alpha = Background.Refine(img, matte, 0);
        var mask = new byte[alpha.Length];
        for (int i = 0; i < mask.Length; i++) mask[i] = alpha[i] > 0.5f ? (byte)255 : (byte)0;
        return mask;
    }
}

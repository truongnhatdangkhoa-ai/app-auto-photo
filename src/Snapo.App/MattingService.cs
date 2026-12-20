using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;
using Snapo.Services;

namespace Snapo.App;

/// <summary>
/// Tách chủ thể khỏi nền bằng mô hình AI chạy ngay trên máy (ONNX, không gửi ảnh đi đâu cả).
/// Mô hình (khoảng 44 MB) được tải một lần ở lần dùng đầu tiên rồi lưu lại trong thư mục dữ liệu của app.
/// </summary>
public static class MattingService
{
    static ModelManager _manager = new(ModelManager.DefaultDirectory);
    static readonly ModelInfo Info = ModelCatalog.Silueta;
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

    /// <summary>Chạy mô hình trên ảnh (nên đưa ảnh đã thu nhỏ) và trả về mặt nạ chủ thể. Cần gọi EnsureModelAsync trước.</summary>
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
}

using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;

namespace Snapo.App;

/// <summary>
/// Tách chủ thể khỏi nền bằng mô hình AI chạy ngay trên máy (ONNX, không gửi ảnh đi đâu cả).
/// Mô hình (khoảng 44 MB) được tải một lần ở lần dùng đầu tiên rồi lưu lại trong thư mục dữ liệu của app.
/// </summary>
public static class MattingService
{
    // Mô hình "silueta" (rút gọn từ U²-Net, giấy phép Apache-2.0) do dự án rembg đăng trên GitHub.
    public const string ModelUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/silueta.onnx";
    public const long ModelBytes = 44173029;

    static InferenceSession? _session;
    static readonly object Gate = new();

    public static string ModelPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto", "models", "silueta.onnx");

    public static bool IsModelReady => File.Exists(ModelPath) && new FileInfo(ModelPath).Length == ModelBytes;

    /// <summary>Tải mô hình nếu chưa có. progress: 0..1.</summary>
    public static async Task EnsureModelAsync(IProgress<double>? progress, CancellationToken ct)
    {
        if (IsModelReady) { progress?.Report(1); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);
        var part = ModelPath + ".part";
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SnapoPhoto");
        using var resp = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? ModelBytes;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(part))
        {
            var buf = new byte[81920];
            long done = 0; int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                progress?.Report(Math.Min(1.0, (double)done / total));
            }
        }
        if (new FileInfo(part).Length != ModelBytes)
        {
            File.Delete(part);
            throw new IOException("Tải mô hình bị thiếu, hãy kiểm tra mạng rồi thử lại.");
        }
        File.Move(part, ModelPath, true);
        progress?.Report(1);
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

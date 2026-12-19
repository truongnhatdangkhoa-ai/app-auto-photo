using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Snapo.Core;

namespace Snapo.App;

/// <summary>
/// Nhận diện người trong ảnh bằng mô hình AI chạy ngay trên máy (u2net_human_seg, Apache-2.0, ONNX).
/// Mô hình (khoảng 176 MB) được tải một lần ở lần dùng đầu tiên rồi lưu lại; ảnh không bị gửi đi đâu cả.
/// </summary>
public static class PersonService
{
    public const string ModelUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2net_human_seg.onnx";
    public const long ModelBytes = 175997641;

    static InferenceSession? _session;
    static readonly object Gate = new();

    public static string ModelPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto", "models", "u2net_human_seg.onnx");

    public static bool IsModelReady => File.Exists(ModelPath) && new FileInfo(ModelPath).Length == ModelBytes;

    public static async Task EnsureModelAsync(IProgress<double>? progress, CancellationToken ct)
    {
        if (IsModelReady) { progress?.Report(1); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);
        var part = ModelPath + ".part";
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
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

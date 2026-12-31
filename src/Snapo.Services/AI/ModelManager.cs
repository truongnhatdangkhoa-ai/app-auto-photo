using System.Security.Cryptography;
using System.Text.Json;

namespace Snapo.Services;

/// <summary>Mô tả một mô hình AI chạy ngay trên máy (ONNX).</summary>
public sealed record ModelInfo(string Id, string DisplayName, string Purpose, string Version, string Url, long Bytes, string Sha256, string License);

public enum ModelState { NotInstalled, Installed, Corrupt }

/// <summary>Danh mục mô hình mà app biết. Dung lượng và SHA-256 lấy từ chính file đã kiểm tra.</summary>
public static class ModelCatalog
{
    public static readonly ModelInfo Silueta = new(
        "silueta", "Tách nền (silueta)", "Xóa nền, thay nền, làm mờ phông", "1",
        "https://github.com/danielgatis/rembg/releases/download/v0.0.0/silueta.onnx",
        44173029, "75da6c8d2f8096ec743d071951be73b4a8bc7b3e51d9a6625d63644f90ffeedb", "Apache-2.0");

    public static readonly ModelInfo HumanSeg = new(
        "u2net_human_seg", "Nhận diện người (u2net_human_seg)", "Tìm người trong ảnh để xóa", "1",
        "https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2net_human_seg.onnx",
        175997641, "01eb6a29a5c4d8edb30b56adad9bb3a2a0535338e480724a213e0acfd2d1c73c", "Apache-2.0");

    public static readonly ModelInfo FaceRestore = new(
        "restoreformer_plus_plus", "Phục hồi khuôn mặt (RestoreFormer++)", "Làm rõ mắt, mũi, miệng của mặt nhỏ, mờ hoặc trong ảnh cũ", "1",
        "https://github.com/facefusion/facefusion-assets/releases/download/models-3.0.0/restoreformer_plus_plus.onnx",
        294264232, "164818b70d1745da4108a45c9263b05452236d14ac0ffab2202af0ac4a438195", "Apache-2.0");

    public static readonly ModelInfo MotionDeblur = new(
        "nafnet_gopro_width32", "Khử nhòe rung tay (NAFNet)", "Gỡ vệt nhòe do rung tay hoặc vật chuyển động", "1",
        "https://storage.googleapis.com/ailia-models/nafnet/NAFNet-GoPro-width32.onnx",
        69732591, "32a602cf7e553a79be57059ccbbdd500345a4b90df305a55724be9d22f6dd115", "MIT");

    public static IReadOnlyList<ModelInfo> All { get; } = new[] { Silueta, HumanSeg, FaceRestore, MotionDeblur };
}

/// <summary>
/// Quản lý mô hình: kiểm tra đã cài chưa, tải (có tiến độ, hủy được), kiểm tra dung lượng + SHA-256, xóa.
/// Mô hình cài một lần rồi chạy offline. Ảnh của người dùng không bao giờ được gửi đi.
/// </summary>
public sealed class ModelManager
{
    public delegate Task<Stream> Opener(string url, CancellationToken ct);

    readonly string _dir;
    readonly Opener _open;

    /// <param name="directory">Thư mục lưu mô hình.</param>
    /// <param name="opener">Cách mở luồng tải về (mặc định HTTP). Tách ra để kiểm thử không cần mạng.</param>
    public ModelManager(string directory, Opener? opener = null)
    {
        _dir = directory;
        _open = opener ?? DefaultOpen;
    }

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto", "models");

    static async Task<Stream> DefaultOpen(string url, CancellationToken ct)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SnapoPhoto");
        var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        return new HttpStream(http, resp, await resp.Content.ReadAsStreamAsync(ct));
    }

    public string PathOf(ModelInfo m) => Path.Combine(_dir, m.Id + ".onnx");
    string MetaOf(ModelInfo m) => Path.Combine(_dir, m.Id + ".json");

    /// <summary>Kiểm tra nhanh bằng dung lượng và bản ghi phiên bản đã xác minh khi cài (không băm lại cả file mỗi lần mở app).</summary>
    public ModelState GetState(ModelInfo m)
    {
        var path = PathOf(m);
        if (!File.Exists(path)) return ModelState.NotInstalled;
        if (new FileInfo(path).Length != m.Bytes) return ModelState.Corrupt;
        if (!File.Exists(MetaOf(m)))
        {
            // Mô hình cài từ bản app cũ (chưa có bản ghi xác minh): băm một lần, đạt thì ghi nhận để khỏi tải lại.
            try
            {
                using var fs = File.OpenRead(path);
                if (Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant() != m.Sha256) return ModelState.Corrupt;
                WriteMeta(m);
                return ModelState.Installed;
            }
            catch { return ModelState.Corrupt; }
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(MetaOf(m)));
            var r = doc.RootElement;
            bool ok = r.GetProperty("sha256").GetString() == m.Sha256 && r.GetProperty("version").GetString() == m.Version;
            return ok ? ModelState.Installed : ModelState.Corrupt;
        }
        catch { return ModelState.Corrupt; }
    }

    public bool IsReady(ModelInfo m) => GetState(m) == ModelState.Installed;

    /// <summary>Băm lại toàn bộ file để kiểm tra nguyên vẹn (dùng cho nút "Kiểm tra").</summary>
    public async Task<bool> VerifyAsync(ModelInfo m, CancellationToken ct = default)
    {
        var path = PathOf(m);
        if (!File.Exists(path) || new FileInfo(path).Length != m.Bytes) return false;
        await using var fs = File.OpenRead(path);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        return hash == m.Sha256;
    }

    /// <summary>Tải mô hình nếu chưa có hoặc bị hỏng. Sai dung lượng / SHA-256 thì xóa file tạm và ném lỗi.</summary>
    public async Task EnsureAsync(ModelInfo m, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (IsReady(m)) { progress?.Report(1); return; }
        Directory.CreateDirectory(_dir);
        var part = PathOf(m) + ".part";
        try
        {
            using var sha = SHA256.Create();
            await using (var src = await _open(m.Url, ct))
            await using (var dst = File.Create(part))
            {
                var buf = new byte[81920];
                long done = 0; int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    sha.TransformBlock(buf, 0, n, null, 0);
                    done += n;
                    progress?.Report(Math.Min(1.0, (double)done / m.Bytes));
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                if (done != m.Bytes) throw new IOException($"Tải mô hình bị thiếu ({done}/{m.Bytes} byte). Hãy kiểm tra mạng rồi thử lại.");
            }
            var hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
            if (hash != m.Sha256) throw new IOException("Mô hình tải về không khớp mã kiểm tra (SHA-256), đã hủy để an toàn.");
            File.Move(part, PathOf(m), true);
            WriteMeta(m);
            progress?.Report(1);
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { /* bỏ qua */ }
            throw;
        }
    }

    void WriteMeta(ModelInfo m) =>
        File.WriteAllText(MetaOf(m), JsonSerializer.Serialize(new { id = m.Id, version = m.Version, sha256 = m.Sha256, bytes = m.Bytes, installed = DateTime.UtcNow }));

    /// <summary>Xóa mô hình khỏi máy. Trả về số byte đã giải phóng.</summary>
    public long Delete(ModelInfo m)
    {
        long freed = 0;
        foreach (var f in new[] { PathOf(m), PathOf(m) + ".part", MetaOf(m) })
        {
            if (!File.Exists(f)) continue;
            freed += new FileInfo(f).Length;
            File.Delete(f);
        }
        return freed;
    }

    /// <summary>Tổng dung lượng mô hình đang chiếm trên đĩa.</summary>
    public long InstalledBytes() => !Directory.Exists(_dir) ? 0 : Directory.GetFiles(_dir).Sum(f => new FileInfo(f).Length);

    sealed class HttpStream : Stream
    {
        readonly HttpClient _c; readonly HttpResponseMessage _r; readonly Stream _s;
        public HttpStream(HttpClient c, HttpResponseMessage r, Stream s) { _c = c; _r = r; _s = s; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => _s.Read(b, o, c);
        public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default) => _s.ReadAsync(b, ct);
        public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        protected override void Dispose(bool d) { if (d) { _s.Dispose(); _r.Dispose(); _c.Dispose(); } base.Dispose(d); }
    }
}

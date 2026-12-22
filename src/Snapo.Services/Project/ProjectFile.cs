using System.Security.Cryptography;
using System.Text.Json;
using Snapo.Core;

namespace Snapo.Services;

/// <summary>Một nét cọ xóa vật, tọa độ theo tỉ lệ ảnh (0..1) để không phụ thuộc kích thước.</summary>
public sealed class StrokeData
{
    public double Radius { get; set; }
    /// <summary>u0,v0,u1,v1,... (số phần tử chẵn).</summary>
    public double[] Points { get; set; } = Array.Empty<double>();
}

/// <summary>Kết quả tách nền và kiểu nền đang áp dụng.</summary>
public sealed class BackgroundData
{
    const int MaxMatteSide = 8192;

    public int MatteWidth { get; set; }
    public int MatteHeight { get; set; }
    /// <summary>Mặt nạ chủ thể, đã nén.</summary>
    public byte[] Matte { get; set; } = Array.Empty<byte>();
    /// <summary>Thứ tự trong danh sách kiểu nền của giao diện.</summary>
    public int Mode { get; set; }
    public double Blur { get; set; }
    public double Softness { get; set; }
    /// <summary>File ảnh nền người dùng đã chọn, giữ nguyên từng byte (null nếu kiểu nền không dùng ảnh).</summary>
    public byte[]? ImageFile { get; set; }
    public string ImageName { get; set; } = "";

    public static BackgroundData From(AlphaMatte matte, int mode, double blur, double softness, byte[]? imageFile, string imageName) => new()
    {
        MatteWidth = matte.Width, MatteHeight = matte.Height, Matte = Packed.Compress(matte.Alpha),
        Mode = mode, Blur = blur, Softness = softness, ImageFile = imageFile, ImageName = imageName,
    };

    /// <exception cref="InvalidDataException">Mặt nạ bị hỏng.</exception>
    public AlphaMatte ToMatte()
    {
        if (MatteWidth is <= 0 or > MaxMatteSide || MatteHeight is <= 0 or > MaxMatteSide)
            throw new InvalidDataException("Mặt nạ tách nền trong dự án bị hỏng.");
        return new AlphaMatte(MatteWidth, MatteHeight, Packed.Decompress(Matte, MatteWidth * MatteHeight));
    }
}

/// <summary>
/// Dự án .snapo: lưu CÁCH chỉnh (thông số, nét cọ), dấu vết ảnh gốc, và kết quả xóa người / thay nền nếu có.
/// Không chứa ảnh gốc và không bao giờ ghi vào ảnh gốc.
/// </summary>
public sealed class ProjectData
{
    public int FormatVersion { get; set; } = 1;
    public string AppVersion { get; set; } = "";
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
    public string SourceName { get; set; } = "";
    /// <summary>Đường dẫn / URI nơi mở ảnh gốc lần cuối (có thể rỗng).</summary>
    public string SourceUri { get; set; } = "";
    public long SourceBytes { get; set; }
    /// <summary>SHA-256 của file ảnh gốc, để biết ảnh có bị thay đổi không.</summary>
    public string SourceSha256 { get; set; } = "";
    public Dictionary<string, string> Values { get; set; } = new();
    public List<StrokeData> Strokes { get; set; } = new();
    /// <summary>Phần ảnh đã đổi do xóa người / vật (định dạng 2).</summary>
    public ImagePatch? Removal { get; set; }
    /// <summary>Thay nền / làm mờ phông đang áp dụng (định dạng 2).</summary>
    public BackgroundData? Background { get; set; }
}

public sealed class ProjectFormatException : Exception
{
    public ProjectFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

public static class ProjectStore
{
    public const int CurrentFormat = 2;
    public const string Extension = ".snapo";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Sha256Of(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static byte[] Serialize(ProjectData p)
    {
        // chỉ nâng số định dạng khi thật sự cần, để dự án đơn giản vẫn mở được bằng app bản cũ
        p.FormatVersion = p.Removal != null || p.Background != null ? 2 : 1;
        return JsonSerializer.SerializeToUtf8Bytes(p, Json);
    }

    public static ProjectData Deserialize(byte[] bytes)
    {
        ProjectData? p;
        try { p = JsonSerializer.Deserialize<ProjectData>(bytes); }
        catch (Exception ex) { throw new ProjectFormatException("File dự án bị hỏng hoặc không phải file .snapo.", ex); }
        if (p == null) throw new ProjectFormatException("File dự án trống.");
        if (p.FormatVersion > CurrentFormat)
            throw new ProjectFormatException($"Dự án này được lưu bằng bản Snapo mới hơn (định dạng {p.FormatVersion}). Hãy cập nhật app để mở.");
        if (p.FormatVersion < 1) throw new ProjectFormatException("File dự án không hợp lệ.");
        p.Values ??= new(); p.Strokes ??= new();
        p.Strokes = p.Strokes.Where(s => s != null && s.Points != null && s.Points.Length >= 2).ToList();
        foreach (var s in p.Strokes) if (s.Points.Length % 2 == 1) s.Points = s.Points[..^1];
        return p;
    }

    /// <summary>Ghi an toàn qua file tạm.</summary>
    public static void Save(string path, ProjectData p)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, Serialize(p));
        File.Move(tmp, path, true);
    }

    public static ProjectData Load(string path) => Deserialize(File.ReadAllBytes(path));
}

/// <summary>Bản nháp tự lưu: mỗi ảnh gốc (theo SHA-256) có một file nháp trong thư mục dữ liệu của app.</summary>
public sealed class DraftStore
{
    readonly string _dir;
    public DraftStore(string directory) => _dir = directory;

    string PathFor(string sourceSha256) => Path.Combine(_dir, sourceSha256[..Math.Min(32, sourceSha256.Length)] + ".snapo");

    public bool Exists(string sourceSha256) => sourceSha256.Length > 0 && File.Exists(PathFor(sourceSha256));

    public void Write(ProjectData p)
    {
        if (p.SourceSha256.Length == 0) return;
        ProjectStore.Save(PathFor(p.SourceSha256), p);
    }

    public ProjectData? Read(string sourceSha256)
    {
        try { return Exists(sourceSha256) ? ProjectStore.Load(PathFor(sourceSha256)) : null; }
        catch { return null; }
    }

    public void Delete(string sourceSha256) { try { if (Exists(sourceSha256)) File.Delete(PathFor(sourceSha256)); } catch { } }

    /// <summary>Xóa các bản nháp cũ hơn số ngày cho trước.</summary>
    public int Purge(int olderThanDays, DateTime? nowUtc = null)
    {
        int n = 0;
        if (!Directory.Exists(_dir)) return 0;
        var limit = (nowUtc ?? DateTime.UtcNow).AddDays(-olderThanDays);
        foreach (var f in Directory.GetFiles(_dir, "*.snapo"))
            if (File.GetLastWriteTimeUtc(f) < limit) { try { File.Delete(f); n++; } catch { } }
        return n;
    }
}

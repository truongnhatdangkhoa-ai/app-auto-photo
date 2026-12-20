using System.Security.Cryptography;
using System.Text.Json;

namespace Snapo.Services;

/// <summary>Một nét cọ xóa vật, tọa độ theo tỉ lệ ảnh (0..1) để không phụ thuộc kích thước.</summary>
public sealed class StrokeData
{
    public double Radius { get; set; }
    /// <summary>u0,v0,u1,v1,... (số phần tử chẵn).</summary>
    public double[] Points { get; set; } = Array.Empty<double>();
}

/// <summary>
/// Dự án .snapo: chỉ lưu CÁCH chỉnh (thông số, nét cọ) và dấu vết ảnh gốc, không chứa ảnh và không bao giờ ghi vào ảnh gốc.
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
}

public sealed class ProjectFormatException : Exception
{
    public ProjectFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

public static class ProjectStore
{
    public const int CurrentFormat = 1;
    public const string Extension = ".snapo";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Sha256Of(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static byte[] Serialize(ProjectData p)
    {
        p.FormatVersion = CurrentFormat;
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

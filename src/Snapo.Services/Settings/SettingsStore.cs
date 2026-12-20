using System.Text.Json;

namespace Snapo.Services;

/// <summary>Cài đặt người dùng, lưu thành file JSON trong thư mục dữ liệu của app.</summary>
public sealed class AppSettings
{
    /// <summary>"jpg" hoặc "png".</summary>
    public string ExportFormat { get; set; } = "jpg";
    public int ExportQuality { get; set; } = 93;
    /// <summary>Cạnh dài nhất khi xuất (điểm ảnh). 0 = giữ nguyên.</summary>
    public int ExportMaxSide { get; set; }
    public bool KeepMetadata { get; set; } = true;
    /// <summary>Thư mục lưu gần nhất (đường dẫn hoặc URI do hệ thống cấp). Rỗng = hỏi mỗi lần.</summary>
    public string LastSaveFolder { get; set; } = "";
    public bool CheckUpdateOnStart { get; set; } = true;
    public bool AutoEnhanceByDefault { get; set; } = true;

    public AppSettings Normalized()
    {
        ExportFormat = ExportFormat == "png" ? "png" : "jpg";
        ExportQuality = Math.Clamp(ExportQuality, 60, 100);
        ExportMaxSide = ExportMaxSide <= 0 ? 0 : Math.Clamp(ExportMaxSide, 256, 20000);
        LastSaveFolder ??= "";
        return this;
    }
}

public sealed class SettingsStore
{
    readonly string _path;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public SettingsStore(string? path = null) => _path = path ?? DefaultPath;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto", "settings.json");

    /// <summary>Đọc cài đặt; thiếu hoặc hỏng thì trả về mặc định (không ném lỗi).</summary>
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return new AppSettings();
            return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings()).Normalized();
        }
        catch { return new AppSettings(); }
    }

    /// <summary>Ghi an toàn: ghi file tạm rồi thay thế để không hỏng file cũ nếu mất điện giữa chừng.</summary>
    public void Save(AppSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s.Normalized(), Json));
        File.Move(tmp, _path, true);
    }
}

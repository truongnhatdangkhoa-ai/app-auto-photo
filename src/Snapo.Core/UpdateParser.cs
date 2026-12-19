using System.Text.Json;

namespace Snapo.Core;

public sealed record UpdateInfo(Version Latest, string Tag, string AssetName, string DownloadUrl, long Size, string Notes);

/// <summary>Đọc thông tin bản phát hành mới nhất từ GitHub (JSON của /releases/latest) và so với phiên bản đang chạy.</summary>
public static class UpdateParser
{
    /// <summary>Đọc "v1.2.3" / "1.2" thành Version(major, minor, patch). Trả về false nếu không đúng dạng số.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim().TrimStart('v', 'V');
        int cut = text.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) text = text[..cut];
        var parts = text.Split('.');
        if (parts.Length is < 1 or > 4) return false;
        var nums = new int[3];
        for (int i = 0; i < parts.Length && i < 3; i++)
            if (!int.TryParse(parts[i], out nums[i]) || nums[i] < 0) return false;
        version = new Version(nums[0], nums[1], nums[2]);
        return true;
    }

    /// <summary>Chuẩn hoá phiên bản của assembly (1.1.0.0) về 3 phần để so sánh.</summary>
    public static Version Normalize(Version v) => new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    /// <param name="isMyAsset">Chọn file cài đặt hợp với nền tảng này (ví dụ tên chứa "win-x64" và đuôi .zip).</param>
    /// <param name="allowedUrlPrefix">Chỉ chấp nhận link tải bắt đầu bằng tiền tố này (kho GitHub của app).</param>
    /// <returns>Thông tin bản mới nếu có và mới hơn bản đang chạy; ngược lại null.</returns>
    public static UpdateInfo? FindUpdate(string releaseJson, Version current, Func<string, bool> isMyAsset, string allowedUrlPrefix)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String) return null;
        string tag = tagEl.GetString() ?? "";
        if (!TryParseVersion(tag, out var latest)) return null;
        if (latest <= Normalize(current)) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

        foreach (var a in assets.EnumerateArray())
        {
            string name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            if (name.Length == 0 || url.Length == 0 || !isMyAsset(name)) continue;
            if (!url.StartsWith(allowedUrlPrefix, StringComparison.Ordinal)) continue;
            long size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
            string notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            return new UpdateInfo(latest, tag, name, url, size, notes);
        }
        return null;
    }
}

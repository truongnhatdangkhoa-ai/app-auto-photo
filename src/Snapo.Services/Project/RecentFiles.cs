using System.Text.Json;

namespace Snapo.Services;

public sealed record RecentEntry(string Uri, string Name, DateTime OpenedUtc, string? ThumbPath);

/// <summary>Danh sách ảnh mở gần đây (mới nhất trước), có ảnh thu nhỏ để hiện trong Thư viện.</summary>
public sealed class RecentFiles
{
    readonly string _path;
    readonly string _thumbDir;
    readonly int _max;
    List<RecentEntry> _items = new();
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public RecentFiles(string? directory = null, int max = 40)
    {
        var dir = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto");
        _path = Path.Combine(dir, "recent.json");
        _thumbDir = Path.Combine(dir, "thumbs");
        _max = Math.Max(1, max);
        Load();
    }

    public IReadOnlyList<RecentEntry> Items => _items;

    void Load()
    {
        try
        {
            if (File.Exists(_path))
                _items = JsonSerializer.Deserialize<List<RecentEntry>>(File.ReadAllText(_path)) ?? new();
        }
        catch { _items = new(); }
    }

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_items, Json));
        File.Move(tmp, _path, true);
    }

    /// <summary>Ghi nhận ảnh vừa mở. thumbJpeg: ảnh thu nhỏ (JPEG) hoặc null.</summary>
    public void Add(string uri, string name, byte[]? thumbJpeg, DateTime? nowUtc = null)
    {
        string? thumb = null;
        if (thumbJpeg is { Length: > 0 })
        {
            Directory.CreateDirectory(_thumbDir);
            thumb = Path.Combine(_thumbDir, ThumbName(uri));
            File.WriteAllBytes(thumb, thumbJpeg);
        }
        _items.RemoveAll(i => i.Uri == uri);
        _items.Insert(0, new RecentEntry(uri, name, nowUtc ?? DateTime.UtcNow, thumb));
        while (_items.Count > _max)
        {
            DeleteThumb(_items[^1]);
            _items.RemoveAt(_items.Count - 1);
        }
        Save();
    }

    public void Remove(string uri)
    {
        foreach (var e in _items.Where(i => i.Uri == uri)) DeleteThumb(e);
        if (_items.RemoveAll(i => i.Uri == uri) > 0) Save();
    }

    public void Clear()
    {
        foreach (var e in _items) DeleteThumb(e);
        _items.Clear();
        Save();
    }

    static string ThumbName(string uri)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(uri));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant() + ".jpg";
    }

    static void DeleteThumb(RecentEntry e)
    {
        try { if (e.ThumbPath != null && File.Exists(e.ThumbPath)) File.Delete(e.ThumbPath); } catch { /* bỏ qua */ }
    }
}

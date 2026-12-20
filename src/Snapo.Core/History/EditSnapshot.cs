using System.Globalization;

namespace Snapo.Core;

/// <summary>
/// Ảnh chụp bất biến của mọi thông số chỉnh sửa (tên thông số → giá trị dạng chữ).
/// Dùng cho Undo/Redo, đặt lại thông số, lưu dự án và áp dụng cùng cấu hình cho nhiều ảnh.
/// </summary>
public sealed class EditSnapshot : IEquatable<EditSnapshot>
{
    readonly SortedDictionary<string, string> _v;

    public EditSnapshot(IEnumerable<KeyValuePair<string, string>> values) => _v = new(values.ToDictionary(k => k.Key, k => k.Value), StringComparer.Ordinal);

    public static EditSnapshot Empty { get; } = new(Array.Empty<KeyValuePair<string, string>>());

    public IReadOnlyDictionary<string, string> Values => _v;
    public string? Get(string key) => _v.TryGetValue(key, out var s) ? s : null;

    public double GetDouble(string key, double fallback = 0) =>
        _v.TryGetValue(key, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;

    public static string Format(double d) => d.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Tên các thông số có giá trị khác nhau giữa hai ảnh chụp (kể cả thông số chỉ có ở một bên).</summary>
    public IReadOnlyList<string> Diff(EditSnapshot other)
    {
        var keys = new SortedSet<string>(_v.Keys, StringComparer.Ordinal);
        keys.UnionWith(other._v.Keys);
        return keys.Where(k => Get(k) != other.Get(k)).ToArray();
    }

    public bool Equals(EditSnapshot? o) => o != null && _v.Count == o._v.Count && Diff(o).Count == 0;
    public override bool Equals(object? obj) => Equals(obj as EditSnapshot);
    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (var kv in _v) { h.Add(kv.Key); h.Add(kv.Value); }
        return h.ToHashCode();
    }
}

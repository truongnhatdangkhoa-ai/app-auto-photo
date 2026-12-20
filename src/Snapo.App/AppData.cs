namespace Snapo.App;

/// <summary>Thư mục dữ liệu của app (cài đặt, ảnh gần đây). Kiểm thử đổi sang thư mục tạm để không đụng dữ liệu thật.</summary>
public static class AppData
{
    public static string Directory { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapoPhoto");
}

/// <summary>Một mục ảnh gần đây để hiện trong Trang chủ / Thư viện.</summary>
public sealed class RecentItem
{
    public RecentItem(string uri, string name, Avalonia.Media.IImage? thumb, string when) { Uri = uri; Name = name; Thumb = thumb; When = when; }
    public string Uri { get; }
    public string Name { get; }
    public Avalonia.Media.IImage? Thumb { get; }
    public string When { get; }
}

/// <summary>Một ảnh đang mở trong dải thumbnail phía dưới.</summary>
public sealed class DocItem
{
    public DocItem(string name, Avalonia.Media.IImage? thumb) { Name = name; Thumb = thumb; }
    public string Name { get; }
    public Avalonia.Media.IImage? Thumb { get; }
}

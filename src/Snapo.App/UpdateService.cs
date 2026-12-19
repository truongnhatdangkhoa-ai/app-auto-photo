using System.Net.Http.Headers;
using System.Reflection;
using Snapo.Core;

namespace Snapo.App;

/// <summary>Phần riêng của từng nền tảng: chọn file cài đặt phù hợp và áp dụng bản mới.</summary>
public interface IUpdatePlatform
{
    /// <summary>Tên file trong Release có dành cho nền tảng này không (ví dụ SnapoPhoto-win-x64.zip).</summary>
    bool IsMyAsset(string assetName);

    /// <summary>Thư mục tạm có thể ghi để lưu file tải về.</summary>
    string DownloadDirectory { get; }

    /// <summary>Cài bản đã tải. Trả về lời nhắn cho người dùng (Windows sẽ tự đóng app và mở lại bản mới).</summary>
    Task<string> ApplyAsync(string downloadedFile);
}

/// <summary>Kiểm tra và tải bản mới từ GitHub Releases của chính kho này (kho công khai, không cần đăng nhập).</summary>
public static class UpdateService
{
    public const string Repo = "truongnhatdangkhoa-ai/app-auto-photo";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
    const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";

    /// <summary>Đặt bởi Desktop / Android khi khởi động. Null (ví dụ khi chạy kiểm thử) = tắt tính năng cập nhật.</summary>
    public static IUpdatePlatform? Platform { get; set; }

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SnapoPhoto", CurrentVersionText));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public static Version CurrentVersion
    {
        get
        {
            var asm = typeof(UpdateService).Assembly;
            string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (UpdateParser.TryParseVersion(info, out var v)) return v;
            return UpdateParser.Normalize(asm.GetName().Version ?? new Version(1, 0, 0));
        }
    }

    public static string CurrentVersionText => CurrentVersion.ToString(3);

    /// <summary>Trả về thông tin bản mới nếu có, ngược lại null. Ném lỗi nếu không có mạng.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        var platform = Platform ?? throw new InvalidOperationException("Nền tảng này chưa hỗ trợ cập nhật.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(20));
        string json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest", cts.Token);
        return UpdateParser.FindUpdate(json, CurrentVersion, platform.IsMyAsset, DownloadPrefix);
    }

    /// <summary>Tải file cài đặt về thư mục tạm, báo tiến độ 0..1. Kiểm tra dung lượng khớp với GitHub báo.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct)
    {
        var platform = Platform ?? throw new InvalidOperationException("Nền tảng này chưa hỗ trợ cập nhật.");
        if (!info.DownloadUrl.StartsWith(DownloadPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Link tải không thuộc kho của Snapo Photo.");

        Directory.CreateDirectory(platform.DownloadDirectory);
        foreach (var old in Directory.GetFiles(platform.DownloadDirectory))
        {
            try { File.Delete(old); } catch { /* file cũ đang bị khoá: bỏ qua */ }
        }
        string target = Path.Combine(platform.DownloadDirectory, Path.GetFileName(info.AssetName));
        string partial = target + ".part";

        using var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? info.Size;
        long done = 0;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(partial))
        {
            var buf = new byte[81920];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report(Math.Min(1.0, (double)done / total));
            }
        }
        if (info.Size > 0 && done != info.Size)
        {
            File.Delete(partial);
            throw new IOException($"Tải về bị thiếu ({done}/{info.Size} byte). Hãy thử lại.");
        }
        File.Move(partial, target, true);
        progress?.Report(1.0);
        return target;
    }
}

using System.Diagnostics;
using System.IO.Compression;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Snapo.App;

namespace Snapo.Desktop;

/// <summary>
/// Cập nhật cho Windows: giải nén bản zip mới vào thư mục tạm, rồi một script nhỏ chờ app đóng,
/// chép đè lên thư mục cài đặt và mở lại app.
/// </summary>
internal sealed class WindowsUpdatePlatform : IUpdatePlatform
{
    public bool IsMyAsset(string assetName) =>
        assetName.Contains("win-x64", StringComparison.OrdinalIgnoreCase) && assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    public string DownloadDirectory => Path.Combine(Path.GetTempPath(), "SnapoPhoto-update", "download");

    public Task<string> ApplyAsync(string downloadedFile)
    {
        string? exe = Environment.ProcessPath;
        string appDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        if (exe == null || !Path.GetFileName(exe).Equals("SnapoPhoto.exe", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult("Đang chạy ở chế độ phát triển nên không tự cập nhật được.");

        // Thư mục cài đặt phải ghi được (ví dụ không nằm trong Program Files).
        try
        {
            string probe = Path.Combine(appDir, ".snapo-write-test");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
        }
        catch
        {
            return Task.FromResult("Thư mục cài đặt không cho ghi nên không tự cập nhật được. Hãy tải bản mới từ trang Releases và giải nén đè lên.");
        }

        string root = Path.Combine(Path.GetTempPath(), "SnapoPhoto-update");
        string staging = Path.Combine(root, "new");
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        ZipFile.ExtractToDirectory(downloadedFile, staging, true);
        if (!File.Exists(Path.Combine(staging, "SnapoPhoto.exe")))
            return Task.FromResult("File cập nhật không hợp lệ (thiếu SnapoPhoto.exe), đã hủy cập nhật.");

        string bat = Path.Combine(root, "apply-update.cmd");
        File.WriteAllText(bat,
            "@echo off\r\n" +
            "set tries=0\r\n" +
            "ping 127.0.0.1 -n 3 >nul\r\n" +
            ":retry\r\n" +
            $"xcopy /y /e /i /q \"{staging}\" \"{appDir}\" >nul\r\n" +
            "if not errorlevel 1 goto done\r\n" +
            "set /a tries+=1\r\n" +
            "if %tries% geq 20 goto fail\r\n" +
            "ping 127.0.0.1 -n 2 >nul\r\n" +
            "goto retry\r\n" +
            ":done\r\n" +
            $"rmdir /s /q \"{staging}\" >nul 2>&1\r\n" +
            $"start \"\" \"{exe}\"\r\n" +
            "exit /b 0\r\n" +
            ":fail\r\n" +
            $"start \"\" \"{UpdateService.ReleasesPage}\"\r\n" +
            "exit /b 1\r\n");

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{bat}\"\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });

        Dispatcher.UIThread.Post(() =>
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life) life.Shutdown();
            else Environment.Exit(0);
        });
        return Task.FromResult("Đang cài bản mới, app sẽ tự mở lại sau vài giây...");
    }
}

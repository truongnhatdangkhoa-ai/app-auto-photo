using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Snapo.App;
using AUri = global::Android.Net.Uri;

namespace Snapo.Android;

/// <summary>
/// Cập nhật cho Android: tải APK về bộ nhớ tạm của app rồi mở trình cài đặt của hệ thống.
/// Android chỉ cho cài đè khi bản mới được ký bằng cùng một khóa với bản đang chạy.
/// </summary>
internal sealed class AndroidUpdatePlatform : IUpdatePlatform
{
    public bool IsMyAsset(string assetName) => assetName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase);

    // Khớp với <cache-path path="updates/"> trong Resources/xml/file_paths.xml
    public string DownloadDirectory => System.IO.Path.Combine(Application.Context.CacheDir!.AbsolutePath, "updates");

    public Task<string> ApplyAsync(string downloadedFile)
    {
        var ctx = Application.Context;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O && !ctx.PackageManager!.CanRequestPackageInstalls())
        {
            var settings = new Intent(Settings.ActionManageUnknownAppSources, AUri.Parse("package:" + ctx.PackageName));
            settings.AddFlags(ActivityFlags.NewTask);
            ctx.StartActivity(settings);
            return Task.FromResult("Hãy bật “Cho phép từ nguồn này” cho Snapo Photo, rồi quay lại và bấm Cập nhật lần nữa.");
        }

        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(ctx, ctx.PackageName + ".fileprovider", new Java.IO.File(downloadedFile))!;
        var install = new Intent(Intent.ActionView);
        install.SetDataAndType(uri, "application/vnd.android.package-archive");
        install.AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
        ctx.StartActivity(install);
        return Task.FromResult("Đã mở trình cài đặt. Bấm “Cập nhật” / “Cài đặt” để hoàn tất. Nếu báo xung đột, hãy gỡ bản cũ rồi cài lại (xem hướng dẫn).");
    }
}

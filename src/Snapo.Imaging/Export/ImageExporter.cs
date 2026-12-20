using Snapo.Core;

namespace Snapo.Imaging;

/// <summary>Lựa chọn khi xuất ảnh.</summary>
public sealed class ExportOptions
{
    public OutputFormat Format { get; init; } = OutputFormat.Jpeg;
    /// <summary>Chất lượng JPEG 60..100.</summary>
    public int Quality { get; init; } = 93;
    /// <summary>Cạnh dài nhất tối đa (điểm ảnh). 0 = giữ nguyên kích thước.</summary>
    public int MaxSide { get; init; }
    /// <summary>Giữ EXIF của ảnh gốc (chỉ áp dụng khi xuất JPEG và ảnh gốc là JPEG).</summary>
    public bool KeepMetadata { get; init; } = true;
}

public static class ImageExporter
{
    /// <summary>Thu nhỏ (nếu cần) rồi mã hóa. sourceFile: nội dung file gốc để sao EXIF (có thể null).</summary>
    public static byte[] Export(PixelImage image, ExportOptions options, byte[]? sourceFile = null)
    {
        var img = options.MaxSide > 0 ? image.Downscale(options.MaxSide) : image;
        int q = Math.Clamp(options.Quality, 60, 100);
        return ImageCodec.Encode(img, options.Format, q, options.KeepMetadata ? sourceFile : null);
    }

    /// <summary>Kích thước ảnh sau khi xuất (để hiển thị trước cho người dùng).</summary>
    public static (int Width, int Height) OutputSize(int width, int height, int maxSide)
    {
        int longest = Math.Max(width, height);
        if (maxSide <= 0 || longest <= maxSide) return (width, height);
        double scale = (double)longest / maxSide;
        return (Math.Max(1, (int)Math.Round(width / scale)), Math.Max(1, (int)Math.Round(height / scale)));
    }
}

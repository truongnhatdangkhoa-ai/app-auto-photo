using SkiaSharp;
using Snapo.Core;

namespace Snapo.Imaging;

public enum OutputFormat { Jpeg, Png }

/// <summary>Đọc / ghi ảnh (JPEG, PNG, BMP, WebP...) bằng SkiaSharp, chuyển từ/đến <see cref="PixelImage"/>.</summary>
public static class ImageCodec
{
    public static readonly string[] SupportedExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };

    public static bool IsSupported(string fileName)
    {
        string ext = Path.GetExtension(fileName);
        return SupportedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Đọc ảnh từ stream, tự xoay đúng chiều theo EXIF.</summary>
    public static PixelImage Load(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        using var data = SKData.CreateCopy(ms.ToArray());
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Không đọc được ảnh này.");

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bmp = new SKBitmap(info);
        var result = codec.GetPixels(info, bmp.GetPixels());
        if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
            throw new InvalidDataException($"Không giải mã được ảnh ({result}).");

        var image = new PixelImage(info.Width, info.Height, bmp.Bytes);
        return image.ApplyExifOrientation((int)codec.EncodedOrigin);
    }

    public static byte[] Encode(PixelImage image, OutputFormat format = OutputFormat.Jpeg, int quality = 93)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var skImage = SKImage.FromPixelCopy(info, image.Rgba, image.Width * 4);
        using var data = skImage.Encode(format == OutputFormat.Png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, quality)
            ?? throw new InvalidOperationException("Không ghi được ảnh.");
        return data.ToArray();
    }
}

namespace Snapo.Core;

/// <summary>Tuỳ chọn nâng cao chạy kèm phong cách.</summary>
public sealed class AdvancedOptions
{
    /// <summary>Khử sương mù (0..1).</summary>
    public double Dehaze { get; init; }
    public SkyMode Sky { get; init; } = SkyMode.None;
    public SkyPreset SkyPreset { get; init; } = SkyPreset.ClearBlue;
    public double SkyStrength { get; init; } = 1.0;
    /// <summary>Phong cách học từ ảnh mẫu (null = không dùng).</summary>
    public StyleProfile? Style { get; init; }
    public double StyleStrength { get; init; } = 0.7;

    public bool IsEmpty => Dehaze <= 0 && Sky == SkyMode.None && Style == null;
}

/// <summary>Chuỗi xử lý đầy đủ: khử sương mù → bầu trời → phong cách → ảnh mẫu.</summary>
public static class Pipeline
{
    public static PixelImage Run(PixelImage src, Look look, ProcessOptions? options = null, AdvancedOptions? advanced = null)
    {
        var img = src;
        if (advanced != null)
        {
            if (advanced.Dehaze > 0) img = Dehaze.Apply(img, advanced.Dehaze);
            if (advanced.Sky != SkyMode.None) img = SkyTool.Apply(img, advanced.Sky, advanced.SkyPreset, advanced.SkyStrength);
        }
        var result = PhotoProcessor.Apply(img, look, options);
        if (advanced?.Style != null)
        {
            double k = advanced.StyleStrength * Math.Clamp(options?.Intensity ?? 1.0, 0, 1);
            result = StyleTransfer.Apply(result, advanced.Style, k);
        }
        return ReferenceEquals(result, src) ? src.Clone() : result;
    }
}

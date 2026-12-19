namespace Snapo.Core;

/// <summary>Tuỳ chọn nâng cao chạy kèm phong cách.</summary>
public sealed class AdvancedOptions
{
    /// <summary>Khử sương mù (0..1).</summary>
    public double Dehaze { get; init; }
    /// <summary>Giảm nhiễu giữ cạnh (0..1).</summary>
    public double Denoise { get; init; }
    /// <summary>HDR nhẹ: cân bằng vùng sáng / tối (0..1).</summary>
    public double LocalTone { get; init; }
    /// <summary>Làm mịn da chỉ ở vùng có màu da (0..1).</summary>
    public double SkinSmooth { get; init; }
    /// <summary>App tự đọc ảnh rồi chọn mức giảm nhiễu / HDR / khử sương / làm mịn da (lấy mức cao hơn giữa tự động và thủ công).</summary>
    public bool AutoEnhance { get; init; }
    public SkyMode Sky { get; init; } = SkyMode.None;
    public SkyPreset SkyPreset { get; init; } = SkyPreset.ClearBlue;
    public double SkyStrength { get; init; } = 1.0;
    /// <summary>Phong cách học từ ảnh mẫu (null = không dùng).</summary>
    public StyleProfile? Style { get; init; }
    public double StyleStrength { get; init; } = 0.7;

    public bool IsEmpty => Dehaze <= 0 && Denoise <= 0 && LocalTone <= 0 && SkinSmooth <= 0 && !AutoEnhance
                           && Sky == SkyMode.None && Style == null;
}

/// <summary>Công cụ hình học và trang trí: căn thẳng, cắt, khung, đóng dấu.</summary>
public sealed class ToolOptions
{
    public bool Straighten { get; init; }
    /// <summary>Tỉ lệ rộng/cao muốn cắt (null = giữ nguyên).</summary>
    public double? CropAspect { get; init; }
    public bool SmartCrop { get; init; } = true;
    public FrameStyle Frame { get; init; } = FrameStyle.None;
    /// <summary>Ảnh dấu (logo / chữ đã vẽ, nền trong suốt). Null = không đóng dấu.</summary>
    public PixelImage? Watermark { get; init; }
    public OverlayPosition WatermarkPosition { get; init; } = OverlayPosition.BottomRight;
    public double WatermarkSize { get; init; } = 0.22;
    public double WatermarkOpacity { get; init; } = 0.85;

    public bool HasGeometry => Straighten || CropAspect != null;
    public bool IsEmpty => !Straighten && CropAspect == null && Frame == FrameStyle.None && Watermark == null;
}

/// <summary>
/// Chuỗi xử lý đầy đủ: xóa vật nhỏ → căn thẳng → cắt → khử sương mù → giảm nhiễu → HDR → bầu trời →
/// phong cách (+ làm mịn da) → ảnh mẫu → khung → đóng dấu.
/// </summary>
public static class Pipeline
{
    public static PixelImage Run(PixelImage src, Look look, ProcessOptions? options = null, AdvancedOptions? advanced = null,
        ToolOptions? tools = null, byte[]? removalMask = null)
    {
        var img = src;

        if (!MaskOps.IsEmpty(removalMask)) img = Inpaint.Remove(img, removalMask!);

        if (tools != null)
        {
            if (tools.Straighten) img = Straighten.Auto(img, out _);
            if (tools.CropAspect is double aspect) img = Cropper.ToAspect(img, aspect, tools.SmartCrop);
        }

        double dehaze = advanced?.Dehaze ?? 0, denoise = advanced?.Denoise ?? 0, tone = advanced?.LocalTone ?? 0, skin = advanced?.SkinSmooth ?? 0;
        if (advanced?.AutoEnhance == true)
        {
            var advice = SceneAdvisor.Analyze(img);
            dehaze = Math.Max(dehaze, advice.Dehaze);
            denoise = Math.Max(denoise, advice.Denoise);
            tone = Math.Max(tone, advice.LocalTone);
            skin = Math.Max(skin, advice.SkinSmooth);
        }

        if (advanced != null)
        {
            if (dehaze > 0) img = Dehaze.Apply(img, dehaze);
            if (denoise > 0) img = Denoise.Apply(img, denoise);
            if (tone > 0) img = LocalTone.Apply(img, tone);
            if (advanced.Sky != SkyMode.None) img = SkyTool.Apply(img, advanced.Sky, advanced.SkyPreset, advanced.SkyStrength);
        }

        var result = PhotoProcessor.Apply(img, look, options);
        if (skin > 0) result = SkinSmooth.Apply(result, skin * Math.Clamp(options?.Intensity ?? 1.0, 0, 1));
        if (advanced?.Style != null)
        {
            double k = advanced.StyleStrength * Math.Clamp(options?.Intensity ?? 1.0, 0, 1);
            result = StyleTransfer.Apply(result, advanced.Style, k);
        }

        if (tools != null)
        {
            result = Frames.Apply(result, tools.Frame);
            if (tools.Watermark != null)
                result = Overlay.Apply(result, tools.Watermark, tools.WatermarkPosition, tools.WatermarkSize, tools.WatermarkOpacity);
        }
        return ReferenceEquals(result, src) ? src.Clone() : result;
    }
}

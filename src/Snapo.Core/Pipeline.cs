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
    /// <summary>Xóa mụn, nốt nhỏ trên da (0..1).</summary>
    public double Blemish { get; init; }
    /// <summary>Tăng độ nét (0..1).</summary>
    public double Sharpen { get; init; }
    /// <summary>Ánh sáng studio tập trung vào chủ thể (0..1).</summary>
    public double Studio { get; init; }
    /// <summary>Thay nền / làm mờ phông (cần mặt nạ chủ thể từ mô hình AI). Chạy đầu tiên.</summary>
    public BackgroundOptions? Background { get; init; }
    /// <summary>Chỉnh màu chuyên nghiệp (phơi sáng, tương phản, nhiệt độ màu...).</summary>
    public GradeOptions? Grade { get; init; }
    /// <summary>App tự đọc ảnh rồi chọn mức giảm nhiễu / HDR / khử sương / làm mịn da (lấy mức cao hơn giữa tự động và thủ công).</summary>
    public bool AutoEnhance { get; init; }
    /// <summary>Mức áp dụng của chế độ tự động chuyên nghiệp (0..1.5, mặc định 1).</summary>
    public double AutoStrength { get; init; } = 1.0;
    public SkyMode Sky { get; init; } = SkyMode.None;
    public SkyPreset SkyPreset { get; init; } = SkyPreset.ClearBlue;
    public double SkyStrength { get; init; } = 1.0;
    /// <summary>Phong cách học từ ảnh mẫu (null = không dùng).</summary>
    public StyleProfile? Style { get; init; }
    public double StyleStrength { get; init; } = 0.7;

    public bool IsEmpty => Dehaze <= 0 && Denoise <= 0 && LocalTone <= 0 && SkinSmooth <= 0 && Blemish <= 0 && Sharpen <= 0 && Studio <= 0
                           && (Grade == null || Grade.IsNeutral) && (Background == null || !Background.IsActive) && !AutoEnhance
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

        if (advanced?.Background is { IsActive: true } bg) img = Snapo.Core.Background.Apply(img, bg);
        if (!MaskOps.IsEmpty(removalMask)) img = Inpaint.Remove(img, removalMask!);

        if (tools != null)
        {
            if (tools.Straighten) img = Straighten.Auto(img, out _);
            if (tools.CropAspect is double aspect) img = Cropper.ToAspect(img, aspect, tools.SmartCrop);
        }

        double dehaze = advanced?.Dehaze ?? 0, denoise = advanced?.Denoise ?? 0, tone = advanced?.LocalTone ?? 0, skin = advanced?.SkinSmooth ?? 0;
        AutoPlan? plan = null;
        if (advanced?.AutoEnhance == true && advanced.AutoStrength > 0)
        {
            plan = AutoPro.Plan(img).Scaled(advanced.AutoStrength);
            if (!plan.Grade.IsNeutral) img = ColorGrade.Apply(img, plan.Grade);   // sửa nền: cân bằng trắng, phơi sáng, vùng sáng / tối, màu
            dehaze = Math.Max(dehaze, plan.Dehaze);
            denoise = Math.Max(denoise, plan.Denoise);
            tone = Math.Max(tone, plan.LocalTone);
            skin = Math.Max(skin, plan.SkinSmooth);
        }

        if (advanced != null)
        {
            if (dehaze > 0) img = Dehaze.Apply(img, dehaze);
            if (denoise > 0) img = Denoise.Apply(img, denoise);
            if (tone > 0) img = LocalTone.Apply(img, tone);
            if (advanced.Sky != SkyMode.None) img = SkyTool.Apply(img, advanced.Sky, advanced.SkyPreset, advanced.SkyStrength);
        }

        var result = PhotoProcessor.Apply(img, look, options);
        double blemish = Math.Max(advanced?.Blemish ?? 0, plan?.Blemish ?? 0);
        if (blemish > 0) result = Blemish.Apply(result, blemish);
        if (skin > 0) result = SkinSmooth.Apply(result, skin * Math.Clamp(options?.Intensity ?? 1.0, 0, 1));
        if (advanced?.Style != null)
        {
            double k = advanced.StyleStrength * Math.Clamp(options?.Intensity ?? 1.0, 0, 1);
            result = StyleTransfer.Apply(result, advanced.Style, k);
        }

        if (advanced?.Grade != null && !advanced.Grade.IsNeutral) result = ColorGrade.Apply(result, advanced.Grade);
        if ((advanced?.Studio ?? 0) > 0) result = StudioLight.Apply(result, advanced!.Studio);
        double sharpen = Math.Max(advanced?.Sharpen ?? 0, plan?.Sharpen ?? 0);
        if (sharpen > 0) result = Sharpen.Apply(result, sharpen);

        if (tools != null)
        {
            result = Frames.Apply(result, tools.Frame);
            if (tools.Watermark != null)
                result = Overlay.Apply(result, tools.Watermark, tools.WatermarkPosition, tools.WatermarkSize, tools.WatermarkOpacity);
        }
        return ReferenceEquals(result, src) ? src.Clone() : result;
    }
}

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
    /// <summary>Cứu ảnh chụp tối: nâng vùng tối, giữ vùng sáng (0..1).</summary>
    public double LowLight { get; init; }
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
    /// <summary>App tự đọc ảnh rồi chỉnh theo từng vùng (AutoPro lập kế hoạch, AutoDevelop thực hiện). Các thanh thủ công cộng thêm sau đó.</summary>
    public bool AutoEnhance { get; init; }
    /// <summary>Mức áp dụng của chế độ tự động chuyên nghiệp (0..1.5, mặc định 1).</summary>
    public double AutoStrength { get; init; } = 1.0;
    /// <summary>
    /// Hàm tìm khuôn mặt (mô hình AI ở tầng ứng dụng). Được gọi sau khi căn thẳng / cắt nên vị trí mặt luôn khớp. Null = không tìm được.
    /// </summary>
    public Func<PixelImage, IReadOnlyList<FaceBox>?>? FaceFinder { get; init; }
    public SkyMode Sky { get; init; } = SkyMode.None;
    public SkyPreset SkyPreset { get; init; } = SkyPreset.ClearBlue;
    public double SkyStrength { get; init; } = 1.0;
    /// <summary>Phong cách học từ ảnh mẫu (null = không dùng).</summary>
    public StyleProfile? Style { get; init; }
    public double StyleStrength { get; init; } = 0.7;

    public bool IsEmpty => LowLight <= 0 && Dehaze <= 0 && Denoise <= 0 && LocalTone <= 0 && SkinSmooth <= 0 && Blemish <= 0 && Sharpen <= 0 && Studio <= 0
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
/// Chuỗi xử lý đầy đủ: xóa vật nhỏ → căn thẳng → cắt → tự động (da mặt, ánh sáng theo vùng, nét) → khử sương mù → giảm nhiễu → HDR → bầu trời →
/// phong cách (+ làm mịn da) → ảnh mẫu → khung → đóng dấu.
/// </summary>
public static class Pipeline
{
    /// <summary>
    /// Chạy chuỗi xử lý. ct: hủy giữa chừng (ném OperationCanceledException giữa hai bước). onPlan: nhận kế hoạch của chế độ tự động
    /// (để hiển thị "App đã làm" mà không phải phân tích ảnh lần thứ hai).
    /// </summary>
    public static PixelImage Run(PixelImage src, Look look, ProcessOptions? options = null, AdvancedOptions? advanced = null,
        ToolOptions? tools = null, byte[]? removalMask = null, CancellationToken ct = default, Action<AutoPlan>? onPlan = null)
    {
        var img = src;
        // Ảnh lớn: mỗi bước tạo một bản sao nên thu dọn ngay bản trung gian cũ, tránh RAM đỉnh tăng gấp nhiều lần.
        bool big = (long)src.Width * src.Height > 6_000_000;
        PixelImage Next(PixelImage prev, PixelImage next)
        {
            ct.ThrowIfCancellationRequested();
            if (big && !ReferenceEquals(prev, next) && !ReferenceEquals(prev, src))
            {
                prev = null!;
                GC.Collect(2, GCCollectionMode.Forced, true);
            }
            return next;
        }

        if (advanced?.Background is { IsActive: true } bg) img = Next(img, Snapo.Core.Background.Apply(img, bg));
        if (!MaskOps.IsEmpty(removalMask)) img = Next(img, Inpaint.Remove(img, removalMask!));

        if (tools != null)
        {
            if (tools.Straighten) img = Next(img, Straighten.Auto(img, out _));
            if (tools.CropAspect is double aspect) img = Next(img, Cropper.ToAspect(img, aspect, tools.SmartCrop));
        }

        double dehaze = advanced?.Dehaze ?? 0, denoise = advanced?.Denoise ?? 0, tone = advanced?.LocalTone ?? 0, skin = advanced?.SkinSmooth ?? 0;
        // trước bước tự động, để chế độ tự động đọc ảnh đã đủ sáng và không nâng chồng lần nữa
        if (advanced?.LowLight > 0) img = Next(img, LowLight.Apply(img, advanced.LowLight));
        bool auto = advanced?.AutoEnhance == true;
        if (auto && advanced!.AutoStrength > 0)
        {
            // Phong cách "Tự động" chính là bộ chỉnh này nên thanh cường độ tác động thẳng vào nó.
            double k = advanced.AutoStrength * (look.IsAuto ? Math.Clamp(options?.Intensity ?? 1.0, 0, 1) : 1);
            var faces = advanced.FaceFinder?.Invoke(img);
            var plan = AutoPro.Plan(img, faces).Scaled(k);
            onPlan?.Invoke(plan);
            if (k > 0)
            {
                if (plan.Denoise > 0) img = Next(img, Snapo.Core.Denoise.Apply(img, plan.Denoise));   // trước khi nâng sáng, lúc nhiễu còn nhỏ
                img = Next(img, FaceRetouch.Apply(img, faces, plan.SkinSmooth));
                img = Next(img, AutoDevelop.Apply(img, plan, faces));
                img = Next(img, Snapo.Core.Sharpen.Natural(img, plan.Sharpen, faces));
            }
        }

        if (advanced != null)
        {
            if (dehaze > 0) img = Next(img, Dehaze.Apply(img, dehaze));
            if (denoise > 0) img = Next(img, Denoise.Apply(img, denoise));
            if (tone > 0) img = Next(img, LocalTone.Apply(img, tone));
            if (advanced.Sky != SkyMode.None) img = Next(img, SkyTool.Apply(img, advanced.Sky, advanced.SkyPreset, advanced.SkyStrength));
        }

        // Ảnh đã được chỉnh tự động thì không cân bằng thêm lần nữa: hai lần chồng nhau làm lệch màu và bệt sáng.
        var lookOptions = auto ? new ProcessOptions { Intensity = options?.Intensity ?? 1.0, AutoCorrect = false, GrainSeed = (options ?? new ProcessOptions()).GrainSeed } : options;
        var result = auto && look.IsAuto ? img : Next(img, PhotoProcessor.Apply(img, look, lookOptions));
        img = null!;
        double blemish = advanced?.Blemish ?? 0;
        if (blemish > 0) result = Next(result, Blemish.Apply(result, blemish));
        if (skin > 0) result = Next(result, SkinSmooth.Apply(result, skin * Math.Clamp(options?.Intensity ?? 1.0, 0, 1)));
        if (advanced?.Style != null)
        {
            double k = advanced.StyleStrength * Math.Clamp(options?.Intensity ?? 1.0, 0, 1);
            result = Next(result, StyleTransfer.Apply(result, advanced.Style, k));
        }

        if (advanced?.Grade != null && !advanced.Grade.IsNeutral) result = Next(result, ColorGrade.Apply(result, advanced.Grade));
        if ((advanced?.Studio ?? 0) > 0) result = Next(result, StudioLight.Apply(result, advanced!.Studio));
        double sharpen = advanced?.Sharpen ?? 0;
        if (sharpen > 0) result = Next(result, Sharpen.Apply(result, sharpen));

        if (tools != null)
        {
            result = Next(result, Frames.Apply(result, tools.Frame));
            if (tools.Watermark != null)
                result = Next(result, Overlay.Apply(result, tools.Watermark, tools.WatermarkPosition, tools.WatermarkSize, tools.WatermarkOpacity));
        }
        return ReferenceEquals(result, src) ? src.Clone() : result;
    }
}

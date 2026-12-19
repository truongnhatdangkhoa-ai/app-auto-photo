namespace Snapo.Core;

/// <summary>Danh sách phong cách có sẵn.</summary>
public static class Looks
{
    public const string AutoId = "auto";

    public static Look Auto { get; } = new(AutoId, "Tự động", "App tự chọn phong cách hợp với ảnh", new LookParams(), IsAuto: true);

    public static Look Vivid { get; } = new("vivid", "Tươi sáng", "Sáng, rực, hợp ảnh hằng ngày", new LookParams
    {
        Exposure = 0.12, Contrast = 0.20, Shadows = 0.25, Highlights = -0.10,
        Saturation = 0.12, Vibrance = 0.35, Sharpen = 0.35,
    });

    public static Look Landscape { get; } = new("landscape", "Phong cảnh", "Trời xanh, cây xanh, chi tiết rõ", new LookParams
    {
        Contrast = 0.25, Highlights = -0.30, Shadows = 0.30, Saturation = 0.08, Vibrance = 0.45,
        Warmth = 0.04, Sharpen = 0.50, Vignette = 0.15,
    });

    public static Look Sunset { get; } = new("sunset", "Hoàng hôn", "Ấm áp, ánh vàng cam", new LookParams
    {
        Contrast = 0.20, Highlights = -0.20, Saturation = 0.12, Vibrance = 0.20, Warmth = 0.35,
        Vignette = 0.25, Sharpen = 0.20, SplitAmount = 0.6,
        ShadowTone = new Tone(0.93, 0.96, 1.06), HighlightTone = new Tone(1.10, 1.00, 0.86),
    });

    public static Look Cinematic { get; } = new("cinematic", "Điện ảnh", "Xanh ngọc - cam, như phim chiếu rạp", new LookParams
    {
        Contrast = 0.30, Saturation = -0.08, Fade = 0.12, Vignette = 0.30, Grain = 0.10, Sharpen = 0.20,
        SplitAmount = 0.8,
        ShadowTone = new Tone(0.84, 1.00, 1.08), HighlightTone = new Tone(1.10, 1.01, 0.86),
    });

    public static Look Film { get; } = new("film", "Film cổ điển", "Màu phai, hạt phim, hoài niệm", new LookParams
    {
        Contrast = 0.10, Saturation = -0.15, Warmth = 0.15, Tint = -0.05, Fade = 0.30,
        Grain = 0.45, Vignette = 0.30, SplitAmount = 0.5,
        ShadowTone = new Tone(0.95, 1.04, 1.00), HighlightTone = new Tone(1.06, 1.00, 0.90),
    });

    public static Look BlackWhite { get; } = new("bw", "Đen trắng", "Tương phản mạnh, nghệ thuật", new LookParams
    {
        Mono = true, Contrast = 0.35, Shadows = 0.10, Grain = 0.20, Vignette = 0.20, Sharpen = 0.30,
    });

    public static Look Portrait { get; } = new("portrait", "Chân dung mịn", "Da mịn, tông ấm dịu", new LookParams
    {
        Exposure = 0.10, Contrast = 0.05, Shadows = 0.20, Highlights = -0.15, Warmth = 0.08,
        Vibrance = 0.10, Saturation = -0.03, Soften = 0.55, Vignette = 0.15,
    });

    public static Look Food { get; } = new("food", "Đồ ăn", "Ấm, bắt mắt, nhìn là thèm", new LookParams
    {
        Contrast = 0.20, Shadows = 0.15, Saturation = 0.25, Vibrance = 0.20, Warmth = 0.12, Sharpen = 0.50,
    });

    public static Look Cool { get; } = new("cool", "Mát biển", "Xanh mát, hợp biển và núi", new LookParams
    {
        Contrast = 0.15, Highlights = -0.15, Shadows = 0.15, Vibrance = 0.30, Warmth = -0.20, Sharpen = 0.35,
        Vignette = 0.10, SplitAmount = 0.3,
        ShadowTone = new Tone(0.92, 1.00, 1.06), HighlightTone = new Tone(1.00, 1.02, 1.04),
    });

    public static IReadOnlyList<Look> All { get; } = new[]
    {
        Auto, Vivid, Landscape, Sunset, Cinematic, Film, BlackWhite, Portrait, Food, Cool,
    };

    public static Look? Find(string id) => All.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Chọn phong cách phù hợp nhất với đặc điểm của ảnh (dùng cho chế độ Tự động).</summary>
    public static Look Suggest(ImageStats s)
    {
        // Cảnh nóng và rất rực (hoàng hôn) trước, vì màu cam đậm dễ bị nhầm với màu da
        if (s.WarmBias > 0.15 && s.MeanSaturation > 0.55) return Sunset;
        // Màu da chỉ tính khi không bị cây cỏ / bầu trời áp đảo (đất nâu dễ bị nhầm là da)
        if (s.SkinFraction > 0.18 && s.SkinFraction >= s.NatureFraction * 0.4) return Portrait;
        if (s.WarmBias > 0.15) return Sunset;
        if (s.NatureFraction > 0.35) return Landscape;
        if (s.MeanSaturation < 0.10) return Film;
        if (s.MeanLuma < 0.30) return Cinematic;
        return Vivid;
    }
}

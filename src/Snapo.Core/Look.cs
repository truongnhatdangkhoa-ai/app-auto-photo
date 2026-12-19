namespace Snapo.Core;

/// <summary>Hệ số nhân màu (1,1,1 = không đổi) dùng cho tông vùng tối / vùng sáng.</summary>
public readonly record struct Tone(double R, double G, double B)
{
    public static Tone Neutral { get; } = new(1, 1, 1);
}

/// <summary>Bộ thông số của một phong cách. Mọi giá trị 0 = không tác động.</summary>
public sealed record LookParams
{
    /// <summary>Độ phơi sáng theo EV (-2..2).</summary>
    public double Exposure { get; init; }
    /// <summary>Tương phản (-1..1).</summary>
    public double Contrast { get; init; }
    /// <summary>Vùng sáng: âm = kéo vùng cháy sáng xuống (-1..1).</summary>
    public double Highlights { get; init; }
    /// <summary>Vùng tối: dương = nâng vùng tối lên (-1..1).</summary>
    public double Shadows { get; init; }
    /// <summary>Độ bão hòa (-1..1).</summary>
    public double Saturation { get; init; }
    /// <summary>Độ rực thông minh: tăng màu nhạt nhiều hơn màu đã đậm (-1..1).</summary>
    public double Vibrance { get; init; }
    /// <summary>Ấm (+) / lạnh (-) (-1..1).</summary>
    public double Warmth { get; init; }
    /// <summary>Sắc tố: dương = ngả hồng tím, âm = ngả xanh lá (-1..1).</summary>
    public double Tint { get; init; }
    /// <summary>Phai màu kiểu phim: nâng vùng đen (0..1).</summary>
    public double Fade { get; init; }
    /// <summary>Tối góc ảnh (0..1).</summary>
    public double Vignette { get; init; }
    /// <summary>Hạt phim (0..1).</summary>
    public double Grain { get; init; }
    /// <summary>Làm nét (0..1).</summary>
    public double Sharpen { get; init; }
    /// <summary>Làm mịn giữ cạnh, hợp chân dung (0..1).</summary>
    public double Soften { get; init; }
    /// <summary>Chuyển đen trắng.</summary>
    public bool Mono { get; init; }
    public Tone ShadowTone { get; init; } = Tone.Neutral;
    public Tone HighlightTone { get; init; } = Tone.Neutral;
    /// <summary>Mức áp dụng tông màu vùng tối/sáng (0..1).</summary>
    public double SplitAmount { get; init; }
}

/// <summary>Một phong cách chỉnh ảnh hiển thị cho người dùng.</summary>
public sealed record Look(string Id, string Name, string Description, LookParams Params, bool IsAuto = false);

namespace Snapo.Core;

/// <summary>Các thanh chỉnh màu kiểu phòng tối (mỗi giá trị từ -1 đến 1, 0 = không đổi).</summary>
public sealed class GradeOptions
{
    /// <summary>Phơi sáng (±1 ≈ ±1.5 stop).</summary>
    public double Exposure { get; init; }
    public double Contrast { get; init; }
    /// <summary>Âm = kéo vùng sáng tối lại để lấy chi tiết (cứu vùng cháy sáng).</summary>
    public double Highlights { get; init; }
    /// <summary>Dương = nâng vùng tối lên.</summary>
    public double Shadows { get; init; }
    /// <summary>Dương = ấm hơn (vàng), âm = lạnh hơn (xanh).</summary>
    public double Temperature { get; init; }
    /// <summary>Dương = ngả hồng tím, âm = ngả xanh lá.</summary>
    public double Tint { get; init; }
    public double Saturation { get; init; }
    /// <summary>Tăng màu cho các vùng nhạt màu, ít đụng vùng đã đậm (an toàn hơn Saturation).</summary>
    public double Vibrance { get; init; }
    /// <summary>Tăng tương phản vùng giữa, làm ảnh "đanh" hơn mà không đổi màu.</summary>
    public double Clarity { get; init; }

    public bool IsNeutral => Math.Abs(Exposure) < 1e-3 && Math.Abs(Contrast) < 1e-3 && Math.Abs(Highlights) < 1e-3
        && Math.Abs(Shadows) < 1e-3 && Math.Abs(Temperature) < 1e-3 && Math.Abs(Tint) < 1e-3
        && Math.Abs(Saturation) < 1e-3 && Math.Abs(Vibrance) < 1e-3 && Math.Abs(Clarity) < 1e-3;
}

public static class ColorGrade
{
    public static PixelImage Apply(PixelImage src, GradeOptions g)
    {
        ArgumentNullException.ThrowIfNull(src);
        if (g == null || g.IsNeutral) return src;
        int w = src.Width, h = src.Height, n = w * h;
        var dst = src.Clone();
        byte[] d = dst.Rgba;

        float expMul = (float)Math.Pow(2, Math.Clamp(g.Exposure, -1, 1) * 1.5);
        float rMul = 1f + 0.22f * (float)Math.Clamp(g.Temperature, -1, 1);
        float bMul = 1f - 0.22f * (float)Math.Clamp(g.Temperature, -1, 1);
        float gMul = 1f - 0.14f * (float)Math.Clamp(g.Tint, -1, 1);
        float rbTint = 1f + 0.05f * (float)Math.Clamp(g.Tint, -1, 1);
        float sh = (float)Math.Clamp(g.Shadows, -1, 1) * 0.32f, hi = (float)Math.Clamp(g.Highlights, -1, 1) * 0.32f;
        float contrast = 1f + 0.85f * (float)Math.Clamp(g.Contrast, -1, 1);
        float sat = 1f + (float)Math.Clamp(g.Saturation, -1, 1);
        float vib = (float)Math.Clamp(g.Vibrance, -1, 1);

        // Làm mờ lớn để lấy "độ sáng nền" cho Clarity
        float[]? baseLuma = null;
        if (Math.Abs(g.Clarity) > 1e-3)
        {
            var blurred = BoxBlur.Apply(src.Rgba, w, h, Math.Max(4, Math.Max(w, h) / 60), 3);
            baseLuma = new float[n];
            for (int i = 0; i < n; i++)
                baseLuma[i] = (0.299f * blurred[i * 4] + 0.587f * blurred[i * 4 + 1] + 0.114f * blurred[i * 4 + 2]) / 255f;
        }
        float clarity = (float)Math.Clamp(g.Clarity, -1, 1) * 0.9f;

        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int p = y * w + x, i = p * 4;
                float r = d[i] / 255f, gg = d[i + 1] / 255f, b = d[i + 2] / 255f;

                r *= expMul * rMul * rbTint; gg *= expMul * gMul; b *= expMul * bMul * rbTint;

                float l = 0.299f * r + 0.587f * gg + 0.114f * b;
                float lc = Math.Clamp(l, 0f, 1f);
                float lift = sh * (1 - lc) * (1 - lc) + hi * lc * lc;
                r += lift; gg += lift; b += lift;

                r = 0.5f + (r - 0.5f) * contrast; gg = 0.5f + (gg - 0.5f) * contrast; b = 0.5f + (b - 0.5f) * contrast;

                if (baseLuma != null)
                {
                    float detail = (0.299f * r + 0.587f * gg + 0.114f * b) - baseLuma[p];
                    float mid = 1f - Math.Abs(2f * lc - 1f) * 0.6f; // mạnh ở vùng giữa, nhẹ ở cực sáng / cực tối
                    float add = detail * clarity * mid;
                    r += add; gg += add; b += add;
                }

                float l2 = 0.299f * r + 0.587f * gg + 0.114f * b;
                float mx = Math.Max(r, Math.Max(gg, b)), mn = Math.Min(r, Math.Min(gg, b));
                float curSat = mx > 1e-4f ? Math.Clamp((mx - mn) / mx, 0f, 1f) : 0f;
                float k = sat * (1f + vib * (1f - curSat));
                r = l2 + (r - l2) * k; gg = l2 + (gg - l2) * k; b = l2 + (b - l2) * k;

                d[i] = (byte)(Math.Clamp(r, 0f, 1f) * 255f + 0.5f);
                d[i + 1] = (byte)(Math.Clamp(gg, 0f, 1f) * 255f + 0.5f);
                d[i + 2] = (byte)(Math.Clamp(b, 0f, 1f) * 255f + 0.5f);
            }
        });
        return dst;
    }
}

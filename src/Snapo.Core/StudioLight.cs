namespace Snapo.Core;

/// <summary>
/// Giả lập đèn studio: một chùm sáng mềm chiếu vào chủ thể (vùng da nếu có, không thì giữa ảnh),
/// viền ảnh tối dần, tăng nhẹ tương phản và ấm vùng sáng. Đây là hiệu ứng ánh sáng 2D, không phải dựng lại ánh sáng 3D.
/// </summary>
public static class StudioLight
{
    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength <= 0.01) return src;
        int w = src.Width, h = src.Height;

        double cx = w / 2.0, cy = h * 0.42;
        var skin = SkinSmooth.SkinMask(src.Downscale(240));
        var small = src.Downscale(240);
        double sx = 0, sy = 0, sw = 0;
        for (int y = 0; y < small.Height; y++)
            for (int x = 0; x < small.Width; x++)
            {
                double m = skin[y * small.Width + x] / 255.0;
                if (m < 0.6) continue;
                sx += x * m; sy += y * m; sw += m;
            }
        if (sw > small.Width * small.Height * 0.02)
        {
            cx = sx / sw / small.Width * w;
            cy = sy / sw / small.Height * h;
        }

        double sigma = Math.Max(w, h) * 0.55;
        var dst = src.Clone();
        byte[] d = dst.Rgba;
        float s = (float)strength;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double dx = x - cx, dy = (y - cy) * 1.15;
                float g = (float)Math.Exp(-(dx * dx + dy * dy) / (2 * sigma * sigma));
                float gain = 1f + s * (0.42f * g - 0.30f * (1f - g));
                int i = (y * w + x) * 4;
                float lum = (0.299f * d[i] + 0.587f * d[i + 1] + 0.114f * d[i + 2]) / 255f;
                float warm = 1f + s * 0.04f * g * lum;
                float r = d[i] * gain * warm, gg = d[i + 1] * gain, b = d[i + 2] * gain / warm;
                // đẩy nhẹ tương phản vùng được chiếu sáng
                float k = 1f + s * 0.12f * g;
                r = 127.5f + (r - 127.5f) * k; gg = 127.5f + (gg - 127.5f) * k; b = 127.5f + (b - 127.5f) * k;
                d[i] = (byte)(r < 0 ? 0 : (r > 255 ? 255 : r + 0.5f));
                d[i + 1] = (byte)(gg < 0 ? 0 : (gg > 255 ? 255 : gg + 0.5f));
                d[i + 2] = (byte)(b < 0 ? 0 : (b > 255 ? 255 : b + 0.5f));
            }
        });
        return dst;
    }
}

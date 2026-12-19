namespace Snapo.Core;

/// <summary>Tăng độ nét chỉ trên độ sáng (không làm viền màu), có ngưỡng để không khuếch đại nhiễu.</summary>
public static class Sharpen
{
    /// <param name="amount">0..1. Trên 0.6 sẽ thêm lớp nét thô hơn để cứu ảnh hơi nhòe (không cứu được ảnh nhòe nặng hoặc rung tay mạnh).</param>
    public static PixelImage Apply(PixelImage src, double amount)
    {
        ArgumentNullException.ThrowIfNull(src);
        amount = Math.Clamp(amount, 0, 1);
        if (amount <= 0.01) return src;
        int w = src.Width, h = src.Height, n = w * h;
        int fineR = Math.Max(2, (int)Math.Round(Math.Max(w, h) / 700.0));
        var fine = BoxBlur.Apply(src.Rgba, w, h, fineR, 3);
        byte[]? coarse = amount > 0.6 ? BoxBlur.Apply(src.Rgba, w, h, fineR * 4, 3) : null;

        var dst = src.Clone();
        byte[] s = src.Rgba, d = dst.Rgba;
        float a1 = (float)(amount * 1.6);
        float a2 = coarse != null ? (float)((amount - 0.6) / 0.4 * 0.6) : 0f;
        const float Thr = 1.5f; // dưới ngưỡng này coi là nhiễu, không làm nét
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                float l = 0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2];
                float lf = 0.299f * fine[i] + 0.587f * fine[i + 1] + 0.114f * fine[i + 2];
                float det = l - lf;
                float add = Math.Sign(det) * Math.Max(0f, Math.Abs(det) - Thr) * a1;
                if (coarse != null)
                {
                    float lc = 0.299f * coarse[i] + 0.587f * coarse[i + 1] + 0.114f * coarse[i + 2];
                    add += (l - lc) * a2;
                }
                add = Math.Clamp(add, -48f, 48f);
                for (int c = 0; c < 3; c++)
                {
                    float v = s[i + c] + add;
                    d[i + c] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v + 0.5f));
                }
            }
        });
        return dst;
    }
}

namespace Snapo.Core;

/// <summary>HDR nhẹ: nén độ chênh sáng giữa vùng sáng và vùng tối nhưng giữ nguyên chi tiết, cứu ảnh ngược sáng.</summary>
public static class LocalTone
{
    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength < 0.01) return src.Clone();

        int w = src.Width, h = src.Height, n = w * h;
        byte[] s = src.Rgba;

        // Ảnh xám để làm mờ rộng, lấy "nền sáng" của ảnh
        var grey = new byte[s.Length];
        Parallel.For(0, n, p =>
        {
            int i = p * 4;
            byte l = (byte)(0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2] + 0.5f);
            grey[i] = grey[i + 1] = grey[i + 2] = l; grey[i + 3] = 255;
        });
        var baseImg = BoxBlur.Apply(grey, w, h, Math.Max(6, Math.Max(w, h) / 30), 3);

        const float Eps = 0.02f;
        double sumLog = 0;
        int step = Math.Max(1, n / 200_000);
        int cnt = 0;
        for (int p = 0; p < n; p += step) { sumLog += Math.Log(baseImg[p * 4] / 255f + Eps); cnt++; }
        float meanLog = (float)(sumLog / cnt);
        float compress = 1f - 0.5f * (float)strength, boost = 1f + 0.4f * (float)strength;

        var d = new byte[s.Length];
        Parallel.For(0, n, p =>
        {
            int i = p * 4;
            float l = (0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2]) / 255f;
            float lb = MathF.Log(baseImg[i] / 255f + Eps);
            float ld = MathF.Log(l + Eps) - lb;
            float lb2 = (lb - meanLog) * compress + meanLog;
            float l2 = MathF.Exp(lb2 + ld * boost) - Eps;
            float ratio = (l2 + Eps) / (l + Eps);
            ratio = ratio < 0.3f ? 0.3f : (ratio > 3.5f ? 3.5f : ratio);
            for (int c = 0; c < 3; c++)
            {
                float v = s[i + c] * ratio;
                d[i + c] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v + 0.5f));
            }
            d[i + 3] = s[i + 3];
        });
        return new PixelImage(w, h, d);
    }
}

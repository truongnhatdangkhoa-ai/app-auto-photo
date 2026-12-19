namespace Snapo.Core;

/// <summary>Giảm nhiễu giữ cạnh (bilateral filter), hợp ảnh chụp thiếu sáng.</summary>
public static class Denoise
{
    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength < 0.01) return src.Clone();

        int r = strength > 0.6 ? 3 : 2, n = 2 * r + 1;
        float sigmaS = r * 0.55f + 0.35f, sigmaR = 10f + 55f * (float)strength;
        var spatial = new float[n * n];
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
                spatial[(dy + r) * n + dx + r] = MathF.Exp(-(dx * dx + dy * dy) / (2f * sigmaS * sigmaS));
        var range = new float[256];
        for (int i = 0; i < 256; i++) range[i] = MathF.Exp(-(i * i) / (2f * sigmaR * sigmaR));

        int w = src.Width, h = src.Height;
        byte[] s = src.Rgba;
        var d = new byte[s.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int cr = s[i], cg = s[i + 1], cb = s[i + 2];
                float sr = 0, sg = 0, sb = 0, sum = 0;
                for (int dy = -r; dy <= r; dy++)
                {
                    int yy = y + dy; yy = yy < 0 ? 0 : (yy >= h ? h - 1 : yy);
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx; xx = xx < 0 ? 0 : (xx >= w ? w - 1 : xx);
                        int j = (yy * w + xx) * 4;
                        int diff = (Math.Abs(s[j] - cr) + Math.Abs(s[j + 1] - cg) + Math.Abs(s[j + 2] - cb)) / 3;
                        float wt = spatial[(dy + r) * n + dx + r] * range[diff];
                        sr += s[j] * wt; sg += s[j + 1] * wt; sb += s[j + 2] * wt; sum += wt;
                    }
                }
                d[i] = (byte)(sr / sum + 0.5f); d[i + 1] = (byte)(sg / sum + 0.5f); d[i + 2] = (byte)(sb / sum + 0.5f);
                d[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, d);
    }
}

namespace Snapo.Core;

/// <summary>
/// Làm mịn da chỉ ở vùng có màu da (dựa trên màu, không phải nhận diện khuôn mặt bằng AI),
/// giữ nguyên mắt, tóc, nền và các cạnh sắc.
/// </summary>
public static class SkinSmooth
{
    /// <summary>Xác suất là da (0..255) cho từng điểm ảnh, đã làm mềm biên.</summary>
    public static byte[] SkinMask(PixelImage img)
    {
        int w = img.Width, h = img.Height, n = w * h;
        byte[] s = img.Rgba;
        var raw = new byte[n * 4];
        Parallel.For(0, n, p =>
        {
            int i = p * 4;
            float r = s[i], g = s[i + 1], b = s[i + 2];
            float y = 0.299f * r + 0.587f * g + 0.114f * b;
            float cb = 128f - 0.168736f * r - 0.331264f * g + 0.5f * b;
            float cr = 128f + 0.5f * r - 0.418688f * g - 0.081312f * b;
            float dcb = (cb - 102f) / 24f, dcr = (cr - 153f) / 22f;
            float prob = 1f - (dcb * dcb + dcr * dcr);
            if (y < 45f || y > 248f) prob = 0;
            prob = prob < 0 ? 0 : (prob > 1 ? 1 : prob);
            byte v = (byte)(prob * 255f);
            raw[i] = raw[i + 1] = raw[i + 2] = v; raw[i + 3] = 255;
        });
        var soft = BoxBlur.Apply(raw, w, h, Math.Max(2, Math.Max(w, h) / 160), 2);
        var mask = new byte[n];
        for (int p = 0; p < n; p++) mask[p] = soft[p * 4];
        return mask;
    }

    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength < 0.01) return src.Clone();

        int w = src.Width, h = src.Height;
        var mask = SkinMask(src);
        var blur = BoxBlur.Apply(src.Rgba, w, h, Math.Max(2, (int)Math.Round(Math.Max(w, h) / 260.0)), 2);
        byte[] s = src.Rgba;
        var d = new byte[s.Length];
        float k = (float)strength * 0.9f;
        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                float l0 = 0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2];
                float l1 = 0.299f * blur[i] + 0.587f * blur[i + 1] + 0.114f * blur[i + 2];
                float diff = MathF.Abs(l0 - l1) / 255f;
                float edge = 1f - Math.Clamp((diff - 0.025f) / 0.10f, 0f, 1f);
                float a = k * (mask[y * w + x] / 255f) * edge;
                for (int c = 0; c < 3; c++) d[i + c] = (byte)(s[i + c] + (blur[i + c] - s[i + c]) * a + 0.5f);
                d[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, d);
    }
}

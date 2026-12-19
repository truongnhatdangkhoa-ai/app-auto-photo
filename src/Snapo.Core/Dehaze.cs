namespace Snapo.Core;

/// <summary>Khử sương mù / mờ đục dựa trên dark channel prior (phiên bản nhẹ, chạy ở độ phân giải thấp).</summary>
public static class Dehaze
{
    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength <= 0) return src.Clone();

        var small = src.Downscale(320);
        int sw = small.Width, sh = small.Height;
        byte[] sp = small.Rgba;

        // Dark channel = min kênh rồi min cục bộ
        var dark = new float[sw * sh];
        for (int i = 0; i < dark.Length; i++)
            dark[i] = Math.Min(sp[i * 4], Math.Min(sp[i * 4 + 1], sp[i * 4 + 2])) / 255f;
        int rad = Math.Max(2, Math.Max(sw, sh) / 60);
        var minDark = MinFilter(dark, sw, sh, rad);

        // Ánh sáng khí quyển: trung bình màu các điểm có dark channel cao nhất (0.5%)
        int count = Math.Max(1, dark.Length / 200);
        var order = Enumerable.Range(0, minDark.Length).OrderByDescending(i => minDark[i]).Take(count).ToArray();
        float ar = 0, ag = 0, ab = 0;
        foreach (int i in order) { ar += sp[i * 4]; ag += sp[i * 4 + 1]; ab += sp[i * 4 + 2]; }
        ar = Math.Max(ar / count / 255f, 0.3f); ag = Math.Max(ag / count / 255f, 0.3f); ab = Math.Max(ab / count / 255f, 0.3f);
        float aMean = (ar + ag + ab) / 3f;

        // Bản đồ truyền sáng, làm mịn để tránh viền
        var trans = new float[sw * sh];
        for (int i = 0; i < trans.Length; i++)
            trans[i] = Math.Clamp(1f - 0.9f * minDark[i] / aMean, 0.25f, 1f);
        trans = Smooth(trans, sw, sh, Math.Max(2, rad));

        int w = src.Width, h = src.Height;
        var dst = new byte[src.Rgba.Length];
        byte[] s = src.Rgba;
        float k = (float)strength;
        Parallel.For(0, h, y =>
        {
            float fy = (y + 0.5f) * sh / h - 0.5f;
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                float fx = (x + 0.5f) * sw / w - 0.5f;
                float t = Bilinear(trans, sw, sh, fx, fy);
                float tt = 1f - k * (1f - t); // strength điều chỉnh mức khử
                tt = MathF.Max(tt, 0.25f);
                float r = (s[i] / 255f - ar) / tt + ar;
                float g = (s[i + 1] / 255f - ag) / tt + ag;
                float b = (s[i + 2] / 255f - ab) / tt + ab;
                dst[i] = ToByte(r); dst[i + 1] = ToByte(g); dst[i + 2] = ToByte(b);
                dst[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, dst);
    }

    static byte ToByte(float v) => (byte)(v < 0 ? 0 : (v > 1 ? 255 : v * 255f + 0.5f));

    internal static float Bilinear(float[] m, int w, int h, float x, float y)
    {
        x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
        float fx = x - x0, fy = y - y0;
        float a = m[y0 * w + x0] * (1 - fx) + m[y0 * w + x1] * fx;
        float b = m[y1 * w + x0] * (1 - fx) + m[y1 * w + x1] * fx;
        return a * (1 - fy) + b * fy;
    }

    static float[] MinFilter(float[] src, int w, int h, int r)
    {
        var tmp = new float[src.Length];
        var dst = new float[src.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float m = float.MaxValue;
                for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) m = Math.Min(m, src[y * w + k]);
                tmp[y * w + x] = m;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float m = float.MaxValue;
                for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) m = Math.Min(m, tmp[k * w + x]);
                dst[y * w + x] = m;
            }
        return dst;
    }

    static float[] Smooth(float[] src, int w, int h, int r)
    {
        var a = (float[])src.Clone();
        var b = new float[src.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0; int n = 0;
                    for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) { s += a[y * w + k]; n++; }
                    b[y * w + x] = s / n;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float s = 0; int n = 0;
                    for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) { s += b[k * w + x]; n++; }
                    a[y * w + x] = s / n;
                }
        }
        return a;
    }
}

namespace Snapo.Core;

/// <summary>
/// Cứu ảnh chụp tối: ước lượng ánh sáng nền (bám cạnh vật), nâng riêng phần tối rồi nhân đều ba kênh nên giữ màu,
/// vùng đã sáng gần như không đổi. Chỗ được nâng nhiều thì khử nhiễu nhiều hơn vì nhiễu cũng bị khuếch đại theo.
/// Bản đồ sáng tính ở cỡ nhỏ cố định nên ảnh xem trước và ảnh xuất ra giống nhau.
/// </summary>
public static class LowLight
{
    const int MapSide = 640;

    /// <param name="amount">0..1. Mức 1 nâng vùng tối nhất khoảng 6 lần.</param>
    public static PixelImage Apply(PixelImage src, double amount)
    {
        ArgumentNullException.ThrowIfNull(src);
        amount = Math.Clamp(amount, 0, 1);
        if (amount < 0.01) return src;
        int w = src.Width, h = src.Height;
        var (ma, mb, mw, mh) = LightMap(src);
        float k = 1f + 5f * (float)amount;
        byte[] s = src.Rgba;
        var d = new byte[s.Length];
        var lift = new byte[w * h];   // mức đã nâng của từng điểm, để biết chỗ nào cần khử nhiễu
        Parallel.For(0, h, y =>
        {
            float my = Math.Clamp((y + 0.5f) * mh / h - 0.5f, 0, mh - 1);
            int y0 = (int)my, y1 = Math.Min(y0 + 1, mh - 1); float ty = my - y0;
            for (int x = 0; x < w; x++)
            {
                float mx = Math.Clamp((x + 0.5f) * mw / w - 0.5f, 0, mw - 1);
                int x0 = (int)mx, x1 = Math.Min(x0 + 1, mw - 1); float tx = mx - x0;
                float w00 = (1 - tx) * (1 - ty), w01 = tx * (1 - ty), w10 = (1 - tx) * ty, w11 = tx * ty;
                int p00 = y0 * mw + x0, p01 = y0 * mw + x1, p10 = y1 * mw + x0, p11 = y1 * mw + x1;
                float a = ma[p00] * w00 + ma[p01] * w01 + ma[p10] * w10 + ma[p11] * w11;
                float b = mb[p00] * w00 + mb[p01] * w01 + mb[p10] * w10 + mb[p11] * w11;

                int i = (y * w + x) * 4;
                float r = s[i] / 255f, g = s[i + 1] / 255f, bl = s[i + 2] / 255f;
                float v = Math.Max(r, Math.Max(g, bl));
                float t = Math.Clamp(a * v + b, 0.012f, 1f);
                // điểm sáng hơn hẳn nền quanh nó thì tính theo chính nó, để không cháy
                t = Math.Max(t, v * 0.8f);
                float gain = (1f - MathF.Pow(1f - t, k)) / t;
                // giữ màu đen thật là đen: phần gần như không có ánh sáng chỉ được nâng một phần
                float deep = Math.Clamp(v / 0.05f, 0f, 1f);
                gain = 1f + (gain - 1f) * (0.45f + 0.55f * deep);
                // điểm càng sáng sẵn thì càng còn ít chỗ để nâng: không bao giờ chạm trắng
                float room = 0.7f * (1f - v);
                if (gain > 1f && room > 1e-4f && v > 0f) gain = (v + room * MathF.Tanh(v * (gain - 1f) / room)) / v;
                else gain = 1f;
                float ev = MathF.Log2(gain);
                float lum = (0.299f * r + 0.587f * g + 0.114f * bl) * gain;
                float sat = 1f - 0.07f * Math.Min(ev, 2.5f);   // nâng nhiều thì màu dễ gắt
                d[i] = B(lum + (r * gain - lum) * sat); d[i + 1] = B(lum + (g * gain - lum) * sat); d[i + 2] = B(lum + (bl * gain - lum) * sat);
                d[i + 3] = s[i + 3];
                lift[y * w + x] = (byte)(Math.Clamp((ev - 0.4f) / 1.6f, 0f, 1f) * 255f);
            }
        });
        var clean = Denoise.Apply(new PixelImage(w, h, d), 0.30).Rgba;
        Parallel.For(0, w * h, p =>
        {
            float m = lift[p] / 255f;
            if (m <= 0) return;
            int i = p * 4;
            for (int c = 0; c < 3; c++) d[i + c] = (byte)(d[i + c] + (clean[i + c] - d[i + c]) * m + 0.5f);
        });
        return new PixelImage(w, h, d);
    }

    /// <summary>Mức làm sáng nên dùng (0..1): 0 khi ảnh đã đủ sáng, cao khi phần lớn ảnh nằm trong tối.</summary>
    public static double Suggest(PixelImage src)
    {
        ArgumentNullException.ThrowIfNull(src);
        var s = src.Downscale(256);
        int n = s.Width * s.Height;
        var v = new float[n];
        for (int i = 0; i < n; i++) v[i] = (0.299f * s.Rgba[i * 4] + 0.587f * s.Rgba[i * 4 + 1] + 0.114f * s.Rgba[i * 4 + 2]) / 255f;
        double dark = v.Count(x => x < 0.2f) / (double)n;
        Array.Sort(v);
        double byMedian = Math.Clamp((0.40 - v[n / 2]) / 0.32, 0, 1);
        double byArea = Math.Clamp((dark - 0.25) / 0.5, 0, 1);   // ngược sáng: nền sáng nhưng chủ thể chìm trong tối
        return Math.Round(0.8 * Math.Max(byMedian, byArea), 2);
    }

    /// <summary>Hệ số (a, b) của guided filter: ánh sáng nền = a * v + b, mượt nhưng vẫn bám cạnh vật.</summary>
    static (float[] a, float[] b, int w, int h) LightMap(PixelImage src)
    {
        var s = src.Downscale(MapSide);
        int w = s.Width, h = s.Height, n = w * h, r = Math.Max(3, Math.Max(w, h) / 24);
        var v = new float[n]; var v2 = new float[n];
        for (int i = 0; i < n; i++)
        {
            v[i] = Math.Max(s.Rgba[i * 4], Math.Max(s.Rgba[i * 4 + 1], s.Rgba[i * 4 + 2])) / 255f;
            v2[i] = v[i] * v[i];
        }
        var m = Mean(v, w, h, r); var m2 = Mean(v2, w, h, r);
        var a = new float[n]; var b = new float[n];
        for (int i = 0; i < n; i++)
        {
            float var = Math.Max(0f, m2[i] - m[i] * m[i]);
            a[i] = var / (var + 0.004f);
            b[i] = (1f - a[i]) * m[i];
        }
        return (Mean(a, w, h, r), Mean(b, w, h, r), w, h);
    }

    static float[] Mean(float[] s, int w, int h, int r)
    {
        var t = new float[s.Length]; var d = new float[s.Length];
        Parallel.For(0, h, y => Line(s, t, y * w, 1, w, r));
        Parallel.For(0, w, x => Line(t, d, x, w, h, r));
        return d;
    }

    static void Line(float[] s, float[] d, int start, int step, int len, int r)
    {
        double sum = 0; int cnt = 0;
        for (int k = 0; k < Math.Min(r, len); k++) { sum += s[start + k * step]; cnt++; }
        for (int k = 0; k < len; k++)
        {
            if (k + r < len) { sum += s[start + (k + r) * step]; cnt++; }
            if (k - r - 1 >= 0) { sum -= s[start + (k - r - 1) * step]; cnt--; }
            d[start + k * step] = (float)(sum / cnt);
        }
    }

    static byte B(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
}

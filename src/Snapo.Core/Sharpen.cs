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

    /// <summary>
    /// Làm nét tự nhiên cho chế độ tự động: bán kính nhỏ, và giá trị mới không vượt quá sáng / tối nhất của các điểm lân cận
    /// nên không có viền trắng quanh vật. Khuôn mặt được làm nét nhẹ hơn để không nổi lỗ chân lông.
    /// </summary>
    public static PixelImage Natural(PixelImage src, double amount, IReadOnlyList<FaceBox>? faces = null)
    {
        ArgumentNullException.ThrowIfNull(src);
        amount = Math.Clamp(amount, 0, 1);
        if (amount <= 0.01) return src;
        int w = src.Width, h = src.Height;
        int r = Math.Max(1, (int)Math.Round(Math.Max(w, h) / 1800.0));
        var blur = BoxBlur.Apply(src.Rgba, w, h, r, 2);
        byte[] s = src.Rgba; var d = new byte[s.Length];
        float a = (float)amount * 1.7f;
        const float Slack = 5f, Thr = 1.2f;
        Parallel.For(0, h, y =>
        {
            int ya = Math.Max(0, y - r), yb = Math.Min(h - 1, y + r);
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                float l = L(s, i), det = l - L(blur, i);
                float add = MathF.Sign(det) * Math.Max(0f, MathF.Abs(det) - Thr) * a;
                if (add != 0)
                {
                    if (faces != null)
                        foreach (var f in faces)
                        {
                            float dx = ((x + 0.5f) / w - f.X - f.W / 2) / (f.W * 0.6f), dy = ((y + 0.5f) / h - f.Y - f.H / 2) / (f.H * 0.6f);
                            add *= 0.55f + 0.45f * AutoDevelop.Smooth(0.7f, 1.3f, dx * dx + dy * dy);
                        }
                    int xa = Math.Max(0, x - r), xb = Math.Min(w - 1, x + r);
                    float mn = l, mx = l;
                    void See(int xx, int yy) { float v = L(s, (yy * w + xx) * 4); if (v < mn) mn = v; if (v > mx) mx = v; }
                    See(xa, y); See(xb, y); See(x, ya); See(x, yb); See(xa, ya); See(xb, ya); See(xa, yb); See(xb, yb);
                    add = Math.Clamp(l + add, mn - Slack, mx + Slack) - l;
                }
                for (int c = 0; c < 3; c++) d[i + c] = (byte)Math.Clamp(s[i + c] + add + 0.5f, 0f, 255f);
                d[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, d);
    }

    static float L(byte[] p, int i) => 0.299f * p[i] + 0.587f * p[i + 1] + 0.114f * p[i + 2];
}

namespace Snapo.Core;

/// <summary>
/// Phần thuần tính toán của "làm nét ảnh mờ bằng AI": đo độ nhòe, chọn cỡ làm việc, chia ô, ghép kết quả.
/// Mạng nơ-ron phóng to 4 lần được đưa vào từ ngoài (xem RestoreService trong app).
/// Ảnh nhòe chứa ít chi tiết hơn số điểm ảnh của nó, nên thu nhỏ đúng bằng độ nhòe rồi cho mạng dựng lại cạnh nét.
/// </summary>
public static class Restore
{
    public const int Scale = 4;
    const int Tile = 224, Pad = 20;

    /// <summary>Mạng nhận ô RGB (3 mặt phẳng, 0..1, w*h) và trả về ô lớn gấp 4 mỗi chiều.</summary>
    public delegate float[] Upscaler(float[] rgb, int w, int h);

    /// <summary>
    /// Độ nhòe (sigma, tính bằng điểm ảnh) của phần nét nhất trong ảnh. So độ dốc của cạnh sau khi làm mờ thêm hai mức đã biết:
    /// cạnh vốn nét thì dốc giảm nhiều, cạnh vốn nhòe thì gần như không đổi.
    /// </summary>
    public static double EstimateBlur(PixelImage src)
    {
        ArgumentNullException.ThrowIfNull(src);
        // đo trên phần giữa ở cỡ thật, thu nhỏ sẽ làm sai độ nhòe
        const int Max = 1600;
        var img = src.Width > Max || src.Height > Max
            ? src.Crop((src.Width - Math.Min(Max, src.Width)) / 2, (src.Height - Math.Min(Max, src.Height)) / 2, Max, Max) : src;
        int w = img.Width, h = img.Height;
        if (w < 32 || h < 32) return 0;
        var l = new float[w * h];
        for (int i = 0; i < l.Length; i++) l[i] = 0.299f * img.Rgba[i * 4] + 0.587f * img.Rgba[i * 4 + 1] + 0.114f * img.Rgba[i * 4 + 2];
        const float S1 = 1.0f, S2 = 2.5f;
        var a = Gauss(l, w, h, S1); var b = Gauss(l, w, h, S2);
        var edges = new List<(float Grad, float Ratio)>();
        for (int y = 8; y < h - 8; y++)
            for (int x = 8; x < w - 8; x++)
            {
                int p = y * w + x;
                float gx = a[p + 1] - a[p - 1], gy = a[p + w] - a[p - w], g = MathF.Sqrt(gx * gx + gy * gy);
                if (g < 5f) continue;
                // chỉ lấy đỉnh của cạnh theo hướng dốc
                int step = Math.Abs(gx) > Math.Abs(gy) ? 1 : w;
                if (g < Grad(a, p - step, w) || g < Grad(a, p + step, w)) continue;
                edges.Add((g, g / Math.Max(Grad(b, p, w), 0.01f)));
            }
        if (edges.Count < 60) return 0;   // ảnh gần như không có cạnh: không kết luận
        edges.Sort((p, q) => q.Grad.CompareTo(p.Grad));
        var ratios = edges.Take(Math.Max(60, edges.Count / 4)).Select(e => e.Ratio).OrderByDescending(r => r).ToList();
        double ratio = ratios[ratios.Count / 3], r2 = ratio * ratio;
        if (r2 <= 1.02) return 8;
        return Math.Clamp(Math.Sqrt(Math.Max(0, (S2 * S2 - r2 * S1 * S1) / (r2 - 1))), 0, 8);
    }

    static float Grad(float[] a, int p, int w)
    {
        float gx = a[p + 1] - a[p - 1], gy = a[p + w] - a[p - w];
        return MathF.Sqrt(gx * gx + gy * gy);
    }

    static float[] Gauss(float[] s, int w, int h, float sigma)
    {
        int r = (int)MathF.Ceiling(sigma * 3);
        var k = new float[2 * r + 1]; float sum = 0;
        for (int i = -r; i <= r; i++) sum += k[i + r] = MathF.Exp(-i * i / (2 * sigma * sigma));
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        var t = new float[s.Length]; var d = new float[s.Length];
        Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { float v = 0; for (int i = -r; i <= r; i++) v += k[i + r] * s[y * w + Math.Clamp(x + i, 0, w - 1)]; t[y * w + x] = v; } });
        Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { float v = 0; for (int i = -r; i <= r; i++) v += k[i + r] * t[Math.Clamp(y + i, 0, h - 1) * w + x]; d[y * w + x] = v; } });
        return d;
    }

    static double BlurFactor(double blur) => Math.Clamp(blur * 0.85 + 0.8, 1.0, 5.0);

    /// <summary>Số lần thu nhỏ trước khi đưa vào mạng, theo độ nhòe và giới hạn điểm ảnh làm việc.</summary>
    public static double WorkFactor(int width, int height, double blur, double maxPixels)
    {
        return Math.Max(BlurFactor(blur), Math.Sqrt((double)width * height / maxPixels));
    }

    /// <summary>Làm nét, giữ nguyên kích thước ảnh. Chạy theo từng ô nên ít tốn RAM; hủy được giữa các ô.</summary>
    public static PixelImage Run(PixelImage src, Upscaler net, double blur, double maxPixels = 1_500_000, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(net);
        int W = src.Width, H = src.Height;
        double f = WorkFactor(W, H, blur, maxPixels);
        var small = f > 1.01 ? Shrink(src, Math.Max(8, (int)Math.Round(W / f)), Math.Max(8, (int)Math.Round(H / f))) : src;
        int w = small.Width, h = small.Height;
        double sx = (double)w / W, sy = (double)h / H;
        // ảnh nét hơn cỡ làm việc (bị thu nhỏ chỉ để chạy nhanh): trả lại chi tiết thật mà bản thu nhỏ đã làm mất
        float keep = (float)Math.Clamp((f / BlurFactor(blur) - 1.0) / 0.6, 0, 1);
        var dst = new PixelImage(W, H);
        byte[] sp = small.Rgba, s = src.Rgba, d = dst.Rgba;
        int tilesX = (w + Tile - 1) / Tile, tilesY = (h + Tile - 1) / Tile, done = 0;
        for (int ty = 0; ty < tilesY; ty++)
            for (int tx = 0; tx < tilesX; tx++)
            {
                ct.ThrowIfCancellationRequested();
                int cx0 = tx * Tile, cy0 = ty * Tile, cx1 = Math.Min(w, cx0 + Tile), cy1 = Math.Min(h, cy0 + Tile);
                // luôn đủ viền đệm bằng cách lặp điểm ở mép, để mép ảnh không bị khác màu
                int ox = cx0 - Pad, oy = cy0 - Pad, iw = cx1 - cx0 + 2 * Pad, ih = cy1 - cy0 + 2 * Pad, n = iw * ih;
                var inp = new float[3 * n];
                for (int y = 0; y < ih; y++)
                    for (int x = 0; x < iw; x++)
                    {
                        int q = (Math.Clamp(oy + y, 0, h - 1) * w + Math.Clamp(ox + x, 0, w - 1)) * 4, p = y * iw + x;
                        inp[p] = sp[q] / 255f; inp[n + p] = sp[q + 1] / 255f; inp[2 * n + p] = sp[q + 2] / 255f;
                    }
                var o = net(inp, iw, ih);
                int ow = iw * Scale, oh = ih * Scale, on = ow * oh;
                if (o.Length != 3 * on) throw new InvalidOperationException("Mô hình làm nét trả về kết quả không đúng cỡ.");

                int X0 = First(cx0, sx), X1 = tx == tilesX - 1 ? W : First(cx1, sx), Y0 = First(cy0, sy), Y1 = ty == tilesY - 1 ? H : First(cy1, sy);
                double stepX = sx * Scale, stepY = sy * Scale;
                int nx = Math.Max(1, (int)Math.Ceiling(stepX)), ny = Math.Max(1, (int)Math.Ceiling(stepY));
                Parallel.For(Y0, Y1, Y =>
                {
                    Span<float> acc = stackalloc float[3];
                    for (int X = X0; X < X1; X++)
                    {
                        acc.Clear();
                        for (int j = 0; j < ny; j++)
                        {
                            double v = (Y + (j + 0.5) / ny) * stepY - oy * Scale - 0.5;
                            int v0 = Math.Clamp((int)v, 0, oh - 2); float fv = (float)Math.Clamp(v - v0, 0, 1);
                            for (int i = 0; i < nx; i++)
                            {
                                double u = (X + (i + 0.5) / nx) * stepX - ox * Scale - 0.5;
                                int u0 = Math.Clamp((int)u, 0, ow - 2); float fu = (float)Math.Clamp(u - u0, 0, 1);
                                int p = v0 * ow + u0;
                                float w00 = (1 - fu) * (1 - fv), w01 = fu * (1 - fv), w10 = (1 - fu) * fv, w11 = fu * fv;
                                for (int c = 0; c < 3; c++, p += on) acc[c] += o[p] * w00 + o[p + 1] * w01 + o[p + ow] * w10 + o[p + ow + 1] * w11;
                            }
                        }
                        int di = (Y * W + X) * 4;
                        for (int c = 0; c < 3; c++)
                        {
                            float val = acc[c] / (nx * ny) * 255f;
                            if (keep > 0) val += keep * (s[di + c] - Bilinear(sp, w, h, (X + 0.5) * sx - 0.5, (Y + 0.5) * sy - 0.5, c));
                            d[di + c] = (byte)Math.Clamp(val + 0.5f, 0f, 255f);
                        }
                        d[di + 3] = s[di + 3];
                    }
                });
                progress?.Report((double)++done / (tilesX * tilesY));
            }
        return dst;

        // điểm ảnh đích đầu tiên có tâm nằm từ cột / hàng 'edge' của ảnh làm việc trở đi
        static int First(int edge, double k) => Math.Max(0, (int)Math.Ceiling(edge / k - 0.5));
    }

    /// <summary>Thu nhỏ có trọng số ở mép ô (tỉ lệ lẻ như 1,3 lần vẫn đều, không răng cưa).</summary>
    static PixelImage Shrink(PixelImage src, int w, int h)
    {
        var dst = new PixelImage(w, h);
        byte[] s = src.Rgba, d = dst.Rgba;
        double kx = (double)src.Width / w, ky = (double)src.Height / h;
        Parallel.For(0, h, y =>
        {
            double y0 = y * ky, y1 = Math.Min(src.Height, y0 + ky);
            for (int x = 0; x < w; x++)
            {
                double x0 = x * kx, x1 = Math.Min(src.Width, x0 + kx), r = 0, g = 0, b = 0, sum = 0;
                for (int yy = (int)y0; yy < y1; yy++)
                {
                    double wy = Math.Min(yy + 1, y1) - Math.Max(yy, y0);
                    for (int xx = (int)x0; xx < x1; xx++)
                    {
                        double q = wy * (Math.Min(xx + 1, x1) - Math.Max(xx, x0));
                        int i = (yy * src.Width + xx) * 4;
                        r += s[i] * q; g += s[i + 1] * q; b += s[i + 2] * q; sum += q;
                    }
                }
                int o = (y * w + x) * 4;
                d[o] = (byte)(r / sum + 0.5); d[o + 1] = (byte)(g / sum + 0.5); d[o + 2] = (byte)(b / sum + 0.5); d[o + 3] = 255;
            }
        });
        return dst;
    }

    static float Bilinear(byte[] s, int w, int h, double x, double y, int c)
    {
        x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
        float fx = (float)(x - x0), fy = (float)(y - y0);
        return (s[(y0 * w + x0) * 4 + c] * (1 - fx) + s[(y0 * w + x1) * 4 + c] * fx) * (1 - fy)
             + (s[(y1 * w + x0) * 4 + c] * (1 - fx) + s[(y1 * w + x1) * 4 + c] * fx) * fy;
    }

    /// <summary>Trộn ảnh gốc với bản đã làm nét (0 = gốc, 1 = làm nét hết mức).</summary>
    public static PixelImage Blend(PixelImage original, PixelImage restored, double amount)
    {
        if (original.Width != restored.Width || original.Height != restored.Height) throw new ArgumentException("Hai ảnh khác kích thước", nameof(restored));
        int k = (int)Math.Round(Math.Clamp(amount, 0, 1) * 256);
        if (k == 256) return restored;
        byte[] a = original.Rgba, b = restored.Rgba;
        var d = new byte[a.Length];
        Parallel.For(0, original.Height, y =>
        {
            int row = original.Width * 4;
            for (int i = y * row; i < (y + 1) * row; i++) d[i] = (byte)((a[i] * (256 - k) + b[i] * k + 128) >> 8);
        });
        return new PixelImage(original.Width, original.Height, d);
    }
}

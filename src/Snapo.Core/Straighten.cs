namespace Snapo.Core;

/// <summary>Tự phát hiện ảnh bị nghiêng (đường chân trời, cột, tòa nhà) và xoay lại cho thẳng.</summary>
public static class Straighten
{
    const double MaxDegrees = 10;

    /// <summary>
    /// Trả về độ nghiêng của các đường gần ngang / gần dọc, theo độ (dương = nghiêng theo chiều kim đồng hồ).
    /// confidence (0..1) cho biết có đủ đường thẳng đáng tin để kết luận hay không.
    /// </summary>
    public static double DetectTilt(PixelImage img, out double confidence)
    {
        confidence = 0;
        var s = img.Downscale(640);
        int w = s.Width, h = s.Height;
        if (w < 16 || h < 16) return 0;
        var luma = new float[w * h];
        for (int i = 0; i < luma.Length; i++)
            luma[i] = 0.299f * s.Rgba[i * 4] + 0.587f * s.Rgba[i * 4 + 1] + 0.114f * s.Rgba[i * 4 + 2];

        var mag = new float[w * h];
        var ang = new float[w * h];
        var magHist = new int[1200];
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                float gx = (luma[i - w + 1] + 2 * luma[i + 1] + luma[i + w + 1]) - (luma[i - w - 1] + 2 * luma[i - 1] + luma[i + w - 1]);
                float gy = (luma[i + w - 1] + 2 * luma[i + w] + luma[i + w + 1]) - (luma[i - w - 1] + 2 * luma[i - w] + luma[i - w + 1]);
                float m = MathF.Sqrt(gx * gx + gy * gy);
                mag[i] = m;
                ang[i] = MathF.Atan2(gy, gx) * 180f / MathF.PI;
                magHist[Math.Min(1199, (int)m)]++;
            }
        // Chỉ lấy 12% điểm có cạnh mạnh nhất
        long strongTarget = (long)((w - 2) * (h - 2) * 0.12), acc = 0;
        int thr = 1199;
        for (int i = 1199; i >= 0; i--) { acc += magHist[i]; if (acc >= strongTarget) { thr = i; break; } }
        thr = Math.Max(thr, 40);

        const double BinSize = 0.25;
        int bins = (int)(2 * MaxDegrees / BinSize) + 1;
        var hist = new double[bins];
        double totalWeight = 0;
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                if (mag[i] < thr) continue;
                totalWeight += mag[i];
                double phi = ang[i] - 90.0; // hướng của đường thẳng
                double delta = phi - 90.0 * Math.Round(phi / 90.0);
                if (Math.Abs(delta) > MaxDegrees) continue;
                hist[(int)Math.Round((delta + MaxDegrees) / BinSize)] += mag[i];
            }
        if (totalWeight <= 0) return 0;

        var smooth = new double[bins];
        double[] kernel = { 1, 2, 3, 2, 1 };
        for (int b = 0; b < bins; b++)
            for (int k = -2; k <= 2; k++)
            {
                int j = b + k;
                if (j >= 0 && j < bins) smooth[b] += hist[j] * kernel[k + 2];
            }
        int peak = 0;
        for (int b = 1; b < bins; b++) if (smooth[b] > smooth[peak]) peak = b;

        double near = 0;
        int span = (int)(1.5 / BinSize);
        for (int b = Math.Max(0, peak - span); b <= Math.Min(bins - 1, peak + span); b++) near += hist[b];
        double inRange = hist.Sum();
        // Đường gần ngang/dọc phải đủ nhiều và tập trung quanh một góc
        confidence = Math.Clamp((near / totalWeight) * 4.0, 0, 1) * (inRange > 0 ? Math.Clamp(near / inRange * 1.5, 0, 1) : 0);
        return peak * BinSize - MaxDegrees;
    }

    /// <summary>Xoay ảnh theo chiều kim đồng hồ một góc (độ), cắt bỏ viền trống và giữ nguyên kích thước ảnh.</summary>
    public static PixelImage Rotate(PixelImage src, double degrees)
    {
        if (Math.Abs(degrees) < 0.01) return src.Clone();
        double a = degrees * Math.PI / 180.0;
        double cos = Math.Cos(a), sin = Math.Sin(a), ac = Math.Abs(cos), as_ = Math.Abs(sin);
        int w = src.Width, h = src.Height;
        double r = (double)w / h;
        // Hình chữ nhật cùng tỉ lệ lớn nhất nằm gọn trong ảnh đã xoay
        double wFit = w / Math.Max(ac + as_ / r, r * as_ + ac);
        double scale = Math.Min(1.0, wFit / w);

        var dst = new PixelImage(w, h);
        byte[] s = src.Rgba, d = dst.Rgba;
        double cx = (w - 1) / 2.0, cy = (h - 1) / 2.0;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double px = (x - cx) * scale, py = (y - cy) * scale;
                double sx = px * cos + py * sin + cx;
                double sy = -px * sin + py * cos + cy;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
                double tx = sx - x0, ty = sy - y0;
                double rr = 0, gg = 0, bb = 0, aa = 0;
                for (int j = 0; j < 4; j++)
                {
                    int xx = Math.Clamp(x0 + (j & 1), 0, w - 1), yy = Math.Clamp(y0 + (j >> 1), 0, h - 1);
                    double wt = ((j & 1) == 0 ? 1 - tx : tx) * ((j >> 1) == 0 ? 1 - ty : ty);
                    int i = (yy * w + xx) * 4;
                    rr += s[i] * wt; gg += s[i + 1] * wt; bb += s[i + 2] * wt; aa += s[i + 3] * wt;
                }
                int o = (y * w + x) * 4;
                d[o] = (byte)(rr + 0.5); d[o + 1] = (byte)(gg + 0.5); d[o + 2] = (byte)(bb + 0.5); d[o + 3] = (byte)(aa + 0.5);
            }
        });
        return dst;
    }

    /// <summary>Tự căn thẳng nếu phát hiện độ nghiêng đáng tin cậy (0.3° đến 10°). Trả về góc đã xoay (0 nếu không đổi).</summary>
    public static PixelImage Auto(PixelImage src, out double appliedDegrees)
    {
        double tilt = DetectTilt(src, out double conf);
        if (conf < 0.35 || Math.Abs(tilt) < 0.3)
        {
            appliedDegrees = 0;
            return src;
        }
        appliedDegrees = -tilt;
        return Rotate(src, appliedDegrees);
    }
}

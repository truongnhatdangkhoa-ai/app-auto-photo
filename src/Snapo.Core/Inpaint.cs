namespace Snapo.Core;

/// <summary>
/// Xóa vật nhỏ (dây điện, người đi ngang, vết bẩn) bằng cách tô lại vùng chọn từ màu xung quanh
/// (thuật toán pull-push nhiều mức độ phân giải). Hợp vật nhỏ; vùng rất lớn sẽ ra mảng màu mờ.
/// </summary>
public static class Inpaint
{
    sealed class Level
    {
        public int W, H;
        public float[] Rgb = Array.Empty<float>();
        public float[] Wt = Array.Empty<float>();
    }

    /// <param name="mask">w*h, giá trị &gt; 127 là vùng cần xóa.</param>
    public static PixelImage Remove(PixelImage src, byte[] mask)
    {
        ArgumentNullException.ThrowIfNull(src);
        int w = src.Width, h = src.Height, n = w * h;
        if (mask.Length != n) throw new ArgumentException("Mặt nạ không khớp kích thước ảnh", nameof(mask));
        if (MaskOps.IsEmpty(mask)) return src;

        var hole = MaskOps.Dilate(mask, w, h, Math.Max(1, Math.Max(w, h) / 600) + 1);
        var level0 = new Level { W = w, H = h, Rgb = new float[n * 3], Wt = new float[n] };
        bool anyKnown = false;
        for (int p = 0; p < n; p++)
        {
            if (hole[p] > 127) continue;
            level0.Wt[p] = 1;
            level0.Rgb[p * 3] = src.Rgba[p * 4]; level0.Rgb[p * 3 + 1] = src.Rgba[p * 4 + 1]; level0.Rgb[p * 3 + 2] = src.Rgba[p * 4 + 2];
            anyKnown = true;
        }
        if (!anyKnown) return src;

        Fill(level0);

        // Thêm chút hạt giống ảnh gốc để vùng được vá không bị "nhựa"
        double sigma = Math.Min(SceneAdvisor.EstimateNoise(src), 3.0);
        var dst = (byte[])src.Rgba.Clone();
        for (int p = 0; p < n; p++)
        {
            if (hole[p] <= 127) continue;
            float noise = sigma > 0.3 ? Noise(p) * (float)sigma : 0f;
            for (int c = 0; c < 3; c++)
            {
                float v = level0.Rgb[p * 3 + c] + noise;
                dst[p * 4 + c] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v + 0.5f));
            }
        }
        return new PixelImage(w, h, dst);
    }

    /// <summary>Lấp các điểm có trọng số 0 trong mảng RGB (w*h*3) bằng màu nội suy từ các điểm đã biết quanh đó. Sửa ngay trên mảng.</summary>
    internal static void Fill(float[] rgb, float[] known, int w, int h) => Fill(new Level { W = w, H = h, Rgb = rgb, Wt = known });

    static void Fill(Level level0)
    {
        // Pull: thu nhỏ, chỉ lấy trung bình các điểm đã biết
        var levels = new List<Level> { level0 };
        while (levels[^1].W > 1 || levels[^1].H > 1)
        {
            var c = levels[^1];
            int nw = (c.W + 1) / 2, nh = (c.H + 1) / 2;
            var nl = new Level { W = nw, H = nh, Rgb = new float[nw * nh * 3], Wt = new float[nw * nh] };
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    float sumW = 0, r = 0, g = 0, b = 0; int count = 0;
                    for (int j = 0; j < 4; j++)
                    {
                        int cx = x * 2 + (j & 1), cy = y * 2 + (j >> 1);
                        if (cx >= c.W || cy >= c.H) continue;
                        int ci = cy * c.W + cx;
                        count++;
                        float wt = c.Wt[ci];
                        sumW += wt; r += c.Rgb[ci * 3] * wt; g += c.Rgb[ci * 3 + 1] * wt; b += c.Rgb[ci * 3 + 2] * wt;
                    }
                    int ni = y * nw + x;
                    if (sumW > 0) { nl.Rgb[ni * 3] = r / sumW; nl.Rgb[ni * 3 + 1] = g / sumW; nl.Rgb[ni * 3 + 2] = b / sumW; }
                    nl.Wt[ni] = Math.Min(1f, sumW / count);
                }
            levels.Add(nl);
        }

        // Push: từ mức thô xuống mức mịn, lấp chỗ trống bằng nội suy từ mức thô hơn
        for (int li = levels.Count - 2; li >= 0; li--)
        {
            var fine = levels[li]; var coarse = levels[li + 1];
            for (int y = 0; y < fine.H; y++)
                for (int x = 0; x < fine.W; x++)
                {
                    int i = y * fine.W + x;
                    float wt = fine.Wt[i];
                    if (wt >= 1f) continue;
                    float fx = (x + 0.5f) / 2f - 0.5f, fy = (y + 0.5f) / 2f - 0.5f;
                    Sample(coarse, fx, fy, out float cr, out float cg, out float cb);
                    fine.Rgb[i * 3] = fine.Rgb[i * 3] * wt + cr * (1 - wt);
                    fine.Rgb[i * 3 + 1] = fine.Rgb[i * 3 + 1] * wt + cg * (1 - wt);
                    fine.Rgb[i * 3 + 2] = fine.Rgb[i * 3 + 2] * wt + cb * (1 - wt);
                    fine.Wt[i] = 1f;
                }
        }
    }

    static void Sample(Level l, float x, float y, out float r, out float g, out float b)
    {
        x = Math.Clamp(x, 0, l.W - 1); y = Math.Clamp(y, 0, l.H - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, l.W - 1), y1 = Math.Min(y0 + 1, l.H - 1);
        float tx = x - x0, ty = y - y0;
        r = g = b = 0;
        for (int j = 0; j < 4; j++)
        {
            int xx = (j & 1) == 0 ? x0 : x1, yy = (j >> 1) == 0 ? y0 : y1;
            float wt = ((j & 1) == 0 ? 1 - tx : tx) * ((j >> 1) == 0 ? 1 - ty : ty);
            int i = yy * l.W + xx;
            r += l.Rgb[i * 3] * wt; g += l.Rgb[i * 3 + 1] * wt; b += l.Rgb[i * 3 + 2] * wt;
        }
    }

    internal static float Noise(int p)
    {
        unchecked
        {
            uint h = (uint)p * 2654435761u;
            h = (h ^ (h >> 15)) * 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFF) / 32767.5f - 1f;
        }
    }
}

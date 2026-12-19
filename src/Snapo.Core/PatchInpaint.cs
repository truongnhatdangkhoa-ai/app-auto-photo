namespace Snapo.Core;

/// <summary>
/// Xóa người / vật lớn: tô lại vùng trống bằng các mảnh ảnh lấy từ chính bức ảnh (PatchMatch nhiều mức phân giải,
/// kiểu "content-aware fill"). Hợp với nền có hoa văn (cỏ, cát, lá, tường, trời, mặt nước); nền có đường nét rõ
/// (cột, mép nhà) có thể bị đứt nét. Chỉ xử lý vùng quanh chỗ cần xóa nên ảnh lớn vẫn chạy được.
/// </summary>
public static class PatchInpaint
{
    const int R = 3;                 // bán kính mảnh (mảnh 7×7)
    const int WorkSide = 900;        // cạnh dài tối đa của vùng xử lý
    const int MinSide = 40;

    sealed class Level
    {
        public int W, H;
        public float[] Orig = Array.Empty<float>();   // ảnh gốc ở mức này (RGB, 0..255)
        public float[] Cur = Array.Empty<float>();    // ảnh đang tô
        public bool[] Hole = Array.Empty<bool>();
        public bool[] SrcOk = Array.Empty<bool>();    // mảnh quanh điểm này không chạm vùng trống
        public int[] Nx = Array.Empty<int>(), Ny = Array.Empty<int>();
        public float[] Cost = Array.Empty<float>();
        public int[] HoleIdx = Array.Empty<int>();
        public int[] Src = Array.Empty<int>();
    }

    /// <param name="mask">w*h, giá trị &gt; 127 là vùng cần xóa.</param>
    public static PixelImage Remove(PixelImage src, byte[] mask, int seed = 12345)
    {
        ArgumentNullException.ThrowIfNull(src);
        int w = src.Width, h = src.Height;
        if (mask.Length != w * h) throw new ArgumentException("Mặt nạ không khớp kích thước ảnh", nameof(mask));
        if (MaskOps.IsEmpty(mask)) return src;

        // 1) khung chứa vùng xóa, nới thêm để có chỗ lấy mẫu
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (mask[y * w + x] > 127) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        int margin = (int)(Math.Max(bw, bh) * 0.7) + 24;
        int cx0 = Math.Max(0, x0 - margin), cy0 = Math.Max(0, y0 - margin);
        int cx1 = Math.Min(w - 1, x1 + margin), cy1 = Math.Min(h - 1, y1 + margin);
        int cw = cx1 - cx0 + 1, ch = cy1 - cy0 + 1;

        // 2) lấy vùng đó ra, thu nhỏ về cỡ xử lý
        double s = Math.Min(1.0, (double)WorkSide / Math.Max(cw, ch));
        int ww = Math.Max(16, (int)Math.Round(cw * s)), wh = Math.Max(16, (int)Math.Round(ch * s));
        var crop = new float[cw * ch * 3];
        var cmask = new byte[cw * ch];
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int sp = ((cy0 + y) * w + cx0 + x), d = y * cw + x;
                crop[d * 3] = src.Rgba[sp * 4]; crop[d * 3 + 1] = src.Rgba[sp * 4 + 1]; crop[d * 3 + 2] = src.Rgba[sp * 4 + 2];
                cmask[d] = mask[sp];
            }
        var cmaskD = MaskOps.Dilate(cmask, cw, ch, Math.Max(2, Math.Max(cw, ch) / 300));
        var small = Resample(crop, cw, ch, ww, wh);
        var hole0 = new bool[ww * wh];
        for (int y = 0; y < wh; y++)
            for (int x = 0; x < ww; x++)
            {
                // vùng trống nếu có điểm nào của ô tương ứng bị chọn
                int sx0 = (int)((long)x * cw / ww), sx1 = Math.Max(sx0, (int)((long)(x + 1) * cw / ww) - 1);
                int sy0 = (int)((long)y * ch / wh), sy1 = Math.Max(sy0, (int)((long)(y + 1) * ch / wh) - 1);
                bool any = false;
                for (int yy = sy0; yy <= sy1 && !any; yy++)
                    for (int xx = sx0; xx <= sx1; xx++)
                        if (cmaskD[Math.Min(ch - 1, yy) * cw + Math.Min(cw - 1, xx)] > 127) { any = true; break; }
                hole0[y * ww + x] = any;
            }

        float[]? solved = Solve(small, hole0, ww, wh, seed);
        if (solved == null) return Inpaint.Remove(src, mask);   // quá ít vùng để lấy mẫu: dùng cách tô đơn giản

        // 3) phóng lời giải lên cỡ thật, chỉ thay vùng bị xóa, viền hòa mềm
        var big = Resample(solved, ww, wh, cw, ch);
        var alpha = new float[cw * ch];
        for (int i = 0; i < alpha.Length; i++) alpha[i] = cmaskD[i] > 127 ? 1f : 0f;
        alpha = Background.BoxFilter(alpha, cw, ch, Math.Max(2, Math.Max(cw, ch) / 250));
        var dst = src.Clone();
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int d = y * cw + x; float a = alpha[d];
                if (a <= 0.003f) continue;
                if (cmaskD[d] > 127) a = Math.Max(a, 0.999f);
                int p = ((cy0 + y) * w + cx0 + x) * 4;
                for (int c = 0; c < 3; c++)
                    dst.Rgba[p + c] = (byte)Math.Clamp(dst.Rgba[p + c] * (1 - a) + big[d * 3 + c] * a + 0.5f, 0, 255);
            }
        return dst;
    }

    // ---------- lời giải trên ảnh đã thu nhỏ ----------
    static float[]? Solve(float[] img, bool[] hole0, int W, int H, int seed)
    {
        // kim tự tháp
        var levels = new List<Level>();
        var cur = new Level { W = W, H = H, Orig = img, Hole = hole0 };
        levels.Add(cur);
        while (Math.Min(cur.W, cur.H) / 2 >= MinSide)
        {
            int nw = cur.W / 2, nh = cur.H / 2;
            var next = new Level { W = nw, H = nh, Orig = new float[nw * nh * 3], Hole = new bool[nw * nh] };
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int a = (2 * y) * cur.W + 2 * x, b = a + 1, c = a + cur.W, d = c + 1;
                    for (int k = 0; k < 3; k++)
                        next.Orig[(y * nw + x) * 3 + k] = (cur.Orig[a * 3 + k] + cur.Orig[b * 3 + k] + cur.Orig[c * 3 + k] + cur.Orig[d * 3 + k]) * 0.25f;
                    next.Hole[y * nw + x] = cur.Hole[a] || cur.Hole[b] || cur.Hole[c] || cur.Hole[d];
                }
            levels.Add(next);
            cur = next;
        }
        foreach (var lv in levels) Prepare(lv);
        if (levels.Any(l => l.Src.Length < 50 || l.HoleIdx.Length == 0)) return null;

        var rnd = new Random(seed);
        // mức thô nhất: tô sơ bằng pull-push
        var top = levels[^1];
        top.Cur = FillSimple(top);
        InitRandom(top, rnd);

        for (int li = levels.Count - 1; li >= 0; li--)
        {
            var lv = levels[li];
            if (li < levels.Count - 1)
            {
                var up = levels[li + 1];
                lv.Cur = (float[])lv.Orig.Clone();
                var upImg = Resample(up.Cur, up.W, up.H, lv.W, lv.H);
                foreach (int p in lv.HoleIdx) { lv.Cur[p * 3] = upImg[p * 3]; lv.Cur[p * 3 + 1] = upImg[p * 3 + 1]; lv.Cur[p * 3 + 2] = upImg[p * 3 + 2]; }
                UpsampleNnf(up, lv, rnd);
            }
            int iters = li == 0 ? 3 : (li >= levels.Count - 2 ? 6 : 4);
            for (int it = 0; it < iters; it++)
            {
                PatchMatch(lv, it * 2, rnd);
                PatchMatch(lv, it * 2 + 1, rnd);
                Vote(lv);
            }
        }
        return levels[0].Cur;
    }

    static void Prepare(Level lv)
    {
        int W = lv.W, H = lv.H;
        var holeList = new List<int>();
        for (int i = 0; i < W * H; i++) if (lv.Hole[i]) holeList.Add(i);
        lv.HoleIdx = holeList.ToArray();
        // mảnh nguồn hợp lệ: nằm trọn trong ảnh và không chứa điểm trống
        var bad = new int[(W + 1) * (H + 1)];   // ảnh tích phân của vùng trống
        for (int y = 0; y < H; y++)
        {
            int run = 0;
            for (int x = 0; x < W; x++)
            {
                run += lv.Hole[y * W + x] ? 1 : 0;
                bad[(y + 1) * (W + 1) + x + 1] = bad[y * (W + 1) + x + 1] + run;
            }
        }
        lv.SrcOk = new bool[W * H];
        var src = new List<int>();
        for (int y = R; y < H - R; y++)
            for (int x = R; x < W - R; x++)
            {
                int cnt = bad[(y + R + 1) * (W + 1) + x + R + 1] - bad[(y - R) * (W + 1) + x + R + 1]
                        - bad[(y + R + 1) * (W + 1) + x - R] + bad[(y - R) * (W + 1) + x - R];
                if (cnt == 0) { lv.SrcOk[y * W + x] = true; src.Add(y * W + x); }
            }
        lv.Src = src.ToArray();
        lv.Nx = new int[W * H]; lv.Ny = new int[W * H]; lv.Cost = new float[W * H];
    }

    static float[] FillSimple(Level lv)
    {
        var px = new PixelImage(lv.W, lv.H);
        var mask = new byte[lv.W * lv.H];
        for (int i = 0; i < mask.Length; i++)
        {
            px.Rgba[i * 4] = (byte)Math.Clamp(lv.Orig[i * 3], 0, 255); px.Rgba[i * 4 + 1] = (byte)Math.Clamp(lv.Orig[i * 3 + 1], 0, 255);
            px.Rgba[i * 4 + 2] = (byte)Math.Clamp(lv.Orig[i * 3 + 2], 0, 255); px.Rgba[i * 4 + 3] = 255;
            mask[i] = lv.Hole[i] ? (byte)255 : (byte)0;
        }
        var filled = Inpaint.Remove(px, mask);
        var cur = (float[])lv.Orig.Clone();
        foreach (int p in lv.HoleIdx) { cur[p * 3] = filled.Rgba[p * 4]; cur[p * 3 + 1] = filled.Rgba[p * 4 + 1]; cur[p * 3 + 2] = filled.Rgba[p * 4 + 2]; }
        return cur;
    }

    static void InitRandom(Level lv, Random rnd)
    {
        foreach (int p in lv.HoleIdx)
        {
            int q = lv.Src[rnd.Next(lv.Src.Length)];
            lv.Nx[p] = q % lv.W; lv.Ny[p] = q / lv.W;
        }
    }

    static void UpsampleNnf(Level up, Level lv, Random rnd)
    {
        foreach (int p in lv.HoleIdx)
        {
            int px = p % lv.W, py = p / lv.W;
            int ux = Math.Min(up.W - 1, px / 2), uy = Math.Min(up.H - 1, py / 2);
            int u = uy * up.W + ux;
            int qx, qy;
            if (up.Hole[u]) { qx = up.Nx[u] * 2 + (px & 1); qy = up.Ny[u] * 2 + (py & 1); }
            else { qx = -1; qy = -1; }
            if (qx < R || qy < R || qx >= lv.W - R || qy >= lv.H - R || !lv.SrcOk[qy * lv.W + qx])
            {
                int q = lv.Src[rnd.Next(lv.Src.Length)];
                qx = q % lv.W; qy = q / lv.W;
            }
            lv.Nx[p] = qx; lv.Ny[p] = qy;
        }
    }

    static float Dist(Level lv, int px, int py, int qx, int qy, float best)
    {
        int W = lv.W, H = lv.H;
        var img = lv.Cur;
        float s = 0;
        for (int dy = -R; dy <= R; dy++)
        {
            int ty = Math.Clamp(py + dy, 0, H - 1), sy = qy + dy;
            int tb = ty * W, sb = sy * W;
            for (int dx = -R; dx <= R; dx++)
            {
                int t = (tb + Math.Clamp(px + dx, 0, W - 1)) * 3, q = (sb + qx + dx) * 3;
                float a = img[t] - img[q], b = img[t + 1] - img[q + 1], c = img[t + 2] - img[q + 2];
                s += a * a + b * b + c * c;
            }
            if (s >= best) return s;
        }
        return s;
    }

    static void PatchMatch(Level lv, int pass, Random rootRnd)
    {
        int W = lv.W, H = lv.H;
        bool forward = (pass & 1) == 0;
        // làm mới chi phí theo ảnh hiện tại
        Parallel.For(0, lv.HoleIdx.Length, i =>
        {
            int p = lv.HoleIdx[i];
            lv.Cost[p] = Dist(lv, p % W, p / W, lv.Nx[p], lv.Ny[p], float.MaxValue);
        });
        int bands = Math.Max(1, Math.Min(Environment.ProcessorCount * 2, H / 16));
        int[] seeds = new int[bands];
        for (int i = 0; i < bands; i++) seeds[i] = rootRnd.Next();
        Parallel.For(0, bands, bi =>
        {
            var rnd = new Random(seeds[bi]);
            int ys = bi * H / bands, ye = (bi + 1) * H / bands;
            for (int yy = 0; yy < ye - ys; yy++)
            {
                int y = forward ? ys + yy : ye - 1 - yy;
                for (int xx = 0; xx < W; xx++)
                {
                    int x = forward ? xx : W - 1 - xx;
                    int p = y * W + x;
                    if (!lv.Hole[p]) continue;
                    int bx = lv.Nx[p], by = lv.Ny[p]; float bc = lv.Cost[p];
                    int step = forward ? 1 : -1;

                    // lan truyền từ hàng xóm
                    int nx = x - step;
                    if (nx >= 0 && nx < W && lv.Hole[y * W + nx])
                    {
                        int n = y * W + nx; int qx = lv.Nx[n] + step, qy = lv.Ny[n];
                        TryCandidate(lv, x, y, qx, qy, ref bx, ref by, ref bc);
                    }
                    int ny = y - step;
                    if (ny >= ys && ny < ye && lv.Hole[ny * W + x])
                    {
                        int n = ny * W + x; int qx = lv.Nx[n], qy = lv.Ny[n] + step;
                        TryCandidate(lv, x, y, qx, qy, ref bx, ref by, ref bc);
                    }
                    // tìm ngẫu nhiên, thu hẹp dần
                    for (int rad = Math.Max(W, H); rad >= 1; rad >>= 1)
                    {
                        int qx = bx + rnd.Next(-rad, rad + 1), qy = by + rnd.Next(-rad, rad + 1);
                        TryCandidate(lv, x, y, qx, qy, ref bx, ref by, ref bc);
                    }
                    lv.Nx[p] = bx; lv.Ny[p] = by; lv.Cost[p] = bc;
                }
            }
        });
    }

    static void TryCandidate(Level lv, int x, int y, int qx, int qy, ref int bx, ref int by, ref float bc)
    {
        if (qx < R || qy < R || qx >= lv.W - R || qy >= lv.H - R) return;
        if (!lv.SrcOk[qy * lv.W + qx]) return;
        float c = Dist(lv, x, y, qx, qy, bc);
        if (c < bc) { bc = c; bx = qx; by = qy; }
    }

    static void Vote(Level lv)
    {
        int W = lv.W, H = lv.H;
        var next = (float[])lv.Cur.Clone();
        Parallel.For(0, lv.HoleIdx.Length, i =>
        {
            int p = lv.HoleIdx[i];
            int x = p % W, y = p / W;
            double r = 0, g = 0, b = 0, wsum = 0;
            for (int dy = -R; dy <= R; dy++)
            {
                int ty = y + dy; if (ty < 0 || ty >= H) continue;
                for (int dx = -R; dx <= R; dx++)
                {
                    int tx = x + dx; if (tx < 0 || tx >= W) continue;
                    int t = ty * W + tx;
                    if (!lv.Hole[t]) continue;
                    int sx = lv.Nx[t] - dx, sy = lv.Ny[t] - dy;     // điểm tương ứng với (x, y) trong mảnh nguồn của t
                    if (sx < 0 || sy < 0 || sx >= W || sy >= H) continue;
                    double wgt = 1.0 / (1.0 + lv.Cost[t] / (49 * 40.0));
                    int s = (sy * W + sx) * 3;
                    r += lv.Cur[s] * wgt; g += lv.Cur[s + 1] * wgt; b += lv.Cur[s + 2] * wgt; wsum += wgt;
                }
            }
            if (wsum > 0) { next[p * 3] = (float)(r / wsum); next[p * 3 + 1] = (float)(g / wsum); next[p * 3 + 2] = (float)(b / wsum); }
        });
        lv.Cur = next;
    }

    /// <summary>Đổi cỡ ảnh RGB (float) bằng nội suy song tuyến, thu nhỏ thì lấy trung bình vùng.</summary>
    static float[] Resample(float[] src, int sw, int sh, int dw, int dh)
    {
        if (sw == dw && sh == dh) return (float[])src.Clone();
        var dst = new float[dw * dh * 3];
        if (dw < sw || dh < sh)
        {
            Parallel.For(0, dh, y =>
            {
                int y0 = (int)((long)y * sh / dh), y1 = Math.Max(y0, (int)((long)(y + 1) * sh / dh) - 1);
                for (int x = 0; x < dw; x++)
                {
                    int x0 = (int)((long)x * sw / dw), x1 = Math.Max(x0, (int)((long)(x + 1) * sw / dw) - 1);
                    double r = 0, g = 0, b = 0; int n = 0;
                    for (int yy = y0; yy <= y1; yy++)
                        for (int xx = x0; xx <= x1; xx++) { int i = (yy * sw + xx) * 3; r += src[i]; g += src[i + 1]; b += src[i + 2]; n++; }
                    int d = (y * dw + x) * 3; dst[d] = (float)(r / n); dst[d + 1] = (float)(g / n); dst[d + 2] = (float)(b / n);
                }
            });
            return dst;
        }
        Parallel.For(0, dh, y =>
        {
            double fy = Math.Clamp((y + 0.5) * sh / dh - 0.5, 0, sh - 1);
            int y0 = (int)fy, y1 = Math.Min(sh - 1, y0 + 1); float wy = (float)(fy - y0);
            for (int x = 0; x < dw; x++)
            {
                double fx = Math.Clamp((x + 0.5) * sw / dw - 0.5, 0, sw - 1);
                int x0 = (int)fx, x1 = Math.Min(sw - 1, x0 + 1); float wx = (float)(fx - x0);
                for (int c = 0; c < 3; c++)
                {
                    float v0 = src[(y0 * sw + x0) * 3 + c] * (1 - wx) + src[(y0 * sw + x1) * 3 + c] * wx;
                    float v1 = src[(y1 * sw + x0) * 3 + c] * (1 - wx) + src[(y1 * sw + x1) * 3 + c] * wx;
                    dst[(y * dw + x) * 3 + c] = v0 * (1 - wy) + v1 * wy;
                }
            }
        });
        return dst;
    }
}

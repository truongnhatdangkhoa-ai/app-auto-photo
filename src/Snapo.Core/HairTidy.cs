namespace Snapo.Core;

/// <summary>
/// Làm gọn tóc rối: tìm sợi tóc bay lòa xòa quanh đầu và tóc con bết trên trán, má rồi lấp bằng nền hoặc da ngay cạnh.
/// Khối tóc chính, mắt, lông mày, mũi, miệng không bị đụng tới. Nền càng nhiều chi tiết (lá cây, hoa văn) thì càng dè dặt,
/// vì ở đó không phân biệt chắc được sợi tóc với hoa văn.
/// </summary>
public static class HairTidy
{
    /// <summary>Cạnh khung vào của mô hình tách tóc. Vào: RGB 0..1 xếp theo điểm ảnh; ra: 6 điểm số mỗi điểm ảnh.</summary>
    public const int ModelSize = 256;
    const int Classes = 6, Hair = 1, Body = 2, Face = 3;   // còn lại: 0 nền, 4 quần áo, 5 phụ kiện
    const int WorkFace = 420, MaxPeople = 8;

    /// <param name="net">Mô hình tách tóc, da, áo, nền.</param>
    /// <param name="count">Số người có tóc được sửa.</param>
    public static PixelImage Apply(PixelImage src, IReadOnlyList<FaceBox> faces, Func<float[], float[]> net, out int count, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(faces);
        ArgumentNullException.ThrowIfNull(net);
        count = 0;
        // mặt nhỏ hơn 50 điểm ảnh thì sợi tóc mảnh hơn một điểm ảnh: không thấy để sửa
        var pick = faces.Where(f => f.W * src.Width >= 50 && f.Points.Length >= 5).OrderByDescending(f => f.W * f.H).Take(MaxPeople).ToList();
        PixelImage? dst = null;
        for (int i = 0; i < pick.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var work = dst ?? src.Clone();
            if (One(work, pick[i], net, ct)) { dst = work; count++; }
            progress?.Report((i + 1.0) / pick.Count);
        }
        return dst ?? src;
    }

    static bool One(PixelImage img, FaceBox f, Func<float[], float[]> net, CancellationToken ct)
    {
        int W = img.Width, H = img.Height;
        float fw = f.W * W, fh = f.H * H, side = Math.Max(fw, fh * 0.8f);
        // khung quanh đầu, đủ rộng cho tóc dài ngang ngực
        int x0 = Math.Clamp((int)(f.X * W + fw / 2 - side * 2f), 0, W - 1), x1 = Math.Clamp((int)(f.X * W + fw / 2 + side * 2f), x0 + 1, W);
        int y0 = Math.Clamp((int)(f.Y * H - side * 1.2f), 0, H - 1), y1 = Math.Clamp((int)(f.Y * H + side * 2.8f), y0 + 1, H);
        var roi = img.Crop(x0, y0, x1 - x0, y1 - y0);
        double k = Math.Min(1.0, WorkFace / side);
        var s = roi.Downscale(Math.Max(16, (int)Math.Round(Math.Max(roi.Width, roi.Height) * k)));
        int w = s.Width, h = s.Height, n = w * h;
        float u = side * w / roi.Width;   // cỡ khuôn mặt trong ảnh làm việc; mọi bán kính tính theo nó
        int R(float t) => Math.Max(1, (int)Math.Round(u * t));

        var p = Segment(s, net);
        ct.ThrowIfCancellationRequested();

        // ---- khối tóc chính: bỏ các lọn mảnh hơn khoảng 1/11 khuôn mặt, làm trơn đường viền
        var hair = new float[n]; var person = new float[n];
        for (int i = 0; i < n; i++)
        {
            float hr = p[Hair][i], bg = p[0][i];
            hair[i] = hr > 0.5f ? 1 : 0;
            person[i] = 1 - bg - hr > 0.5f ? 1 : 0;
        }
        int ro = R(0.045f);
        var solid = AutoDevelop.Mean(Max(AutoDevelop.MinFilter(hair, w, h, ro), w, h, ro), w, h, R(0.02f));
        for (int i = 0; i < n; i++) solid[i] = solid[i] > 0.5f ? 1 : 0;
        // phép co giãn gọt mất góc nhọn của khối tóc: trả lại phần tóc nằm sát khối
        var core = Distance(solid, w, h);
        for (int i = 0; i < n; i++) if (hair[i] > 0 && core[i] <= u * 0.03f) solid[i] = 1;
        if (solid.Sum() < u * u * 0.03f) return false;   // không có tóc (đội mũ, cạo đầu)
        var far = Distance(solid, w, h);
        var farPerson = Distance(person, w, h);

        var lum = new float[n];
        for (int i = 0; i < n; i++) lum[i] = 0.299f * s.Rgba[i * 4] + 0.587f * s.Rgba[i * 4 + 1] + 0.114f * s.Rgba[i * 4 + 2];

        // ---- sợi bay trên nền
        // sát tóc nhận cả lọn nhỏ, ra xa chỉ nhận sợi mảnh để không xóa nhầm cọng cỏ, cành cây
        float[] near = Thin(lum, w, h, R(0.022f)), thin = Thin(lum, w, h, R(0.011f));
        float reach = u * 0.6f;   // đủ xa để sợi dài không bị cắt nửa chừng
        // nền có hoa văn đến đâu thì đo ở vòng ngoài tầm tóc, rồi suy vào trong: mỗi phía của đầu có ngưỡng riêng
        var busy = new float[n * 3]; var ring = new float[n]; var all = new List<float>();
        for (int i = 0; i < n; i++)
        {
            if (far[i] <= reach || far[i] > reach * 1.8f || farPerson[i] <= u * 0.05f) continue;
            ring[i] = 1; busy[i * 3] = near[i]; all.Add(busy[i * 3]);
        }
        if (all.Count < 100) return false;
        all.Sort();
        float floor = Math.Max(4f, all[(int)(all.Count * 0.88)] * 1.25f);
        Inpaint.Fill(busy, ring, w, h);
        var rough = new float[n]; for (int i = 0; i < n; i++) rough[i] = busy[i * 3];
        rough = AutoDevelop.Mean(rough, w, h, R(0.12f));
        var airy = AutoDevelop.Mean(p[0], w, h, R(0.06f));   // quanh đó phải có nền thật, không phải khe giữa tóc và vai
        var cand = new bool[n];
        for (int i = 0; i < n; i++)
        {
            if (solid[i] > 0 || far[i] > reach || farPerson[i] < 2.5f || airy[i] < 0.3f) continue;
            float limit = Math.Max(floor, rough[i] * 2.6f) * (0.75f + 0.75f * far[i] / reach) * (1f - 0.4f * p[Hair][i]);
            cand[i] = (far[i] < u * 0.06f ? near : thin)[i] > limit;
        }
        var strands = Threads(cand, far, w, h, u * 0.10f, u * 0.04f);

        // ---- tóc con trên trán, má
        var marks = f.Points.Select(q => (x: (q.X * W - x0) * w / roi.Width, y: (q.Y * H - y0) * h / roi.Height)).ToArray();
        float cx = (f.X * W + fw / 2 - x0) * w / roi.Width, top = (f.Y * H - y0) * h / roi.Height, bw = fw * w / roi.Width, bh = fh * h / roi.Height;
        float eyeLine = (marks[0].y + marks[1].y) / 2;
        int rk = R(0.032f);
        float[] skinDark = Neg(AutoDevelop.MinFilter(Max(lum, w, h, rk), w, h, rk), lum);
        var zone = new bool[n]; var cand2 = new bool[n];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (solid[i] > 0 || p[0][i] > 0.5f || !OnFace(x, y, marks, cx, top, bw, bh, u)) continue;
            zone[i] = true;
            if (y > eyeLine && p[Hair][i] < 0.25f) continue;   // má: chỉ nhận chỗ mô hình thấy là tóc
            cand2[i] = skinDark[i] > Math.Max(3f, 0.07f * (lum[i] + skinDark[i]));
        }
        var baby = Threads(cand2, far, w, h, u * 0.08f, u * 0.10f, p[Hair]);   // phải có chỗ mô hình nhận là tóc: nếp nhăn, bóng má thì không

        // ---- lấp: nền chỉ lấy màu nền, da chỉ lấy màu da
        var onAir = new float[n]; var onSkin = new float[n];
        bool any = false;
        for (int i = 0; i < n; i++) { if (strands[i]) { onAir[i] = 1; any = true; } if (baby[i]) { onSkin[i] = 1; any = true; } }
        if (!any) return false;
        onAir = Max(onAir, w, h, R(0.007f)); onSkin = Max(onSkin, w, h, R(0.012f));
        for (int i = 0; i < n; i++)
        {
            if (solid[i] > 0 || zone[i] || farPerson[i] < 1.5f) onAir[i] = 0;
            if (solid[i] > 0 || !zone[i]) onSkin[i] = 0;
        }
        var air = Patch(s, onAir, i => solid[i] == 0 && farPerson[i] > 2.5f && hair[i] == 0 && !cand[i], 1);
        var bare = Patch(s, onSkin, i => zone[i] && !cand2[i] && far[i] > u * 0.02f, R(0.02f));
        // sát khối tóc thì lấp nhẹ dần: chân tóc nhạt dần ra trán, không thành đường cắt
        for (int i = 0; i < n; i++) onSkin[i] *= AutoDevelop.Smooth(0f, u * 0.09f, far[i]);
        onAir = AutoDevelop.Mean(onAir, w, h, 1); onSkin = AutoDevelop.Mean(onSkin, w, h, R(0.008f));
        var a = new float[n]; var fill = new float[n * 3];
        for (int i = 0; i < n; i++)
        {
            bool face = onSkin[i] >= onAir[i];
            a[i] = Math.Max(onAir[i], onSkin[i]);
            for (int q = 0; q < 3; q++) fill[i * 3 + q] = (face ? bare : air)[i * 3 + q];
        }
        for (int i = 0; i < n; i++) if (solid[i] > 0) a[i] = 0;

        Paste(img, x0, y0, roi, s, a, fill);
        return true;
    }

    /// <summary>Màu thay cho các điểm cần lấp, nội suy từ những điểm dùng được quanh đó rồi làm mịn nhẹ.</summary>
    static float[] Patch(PixelImage s, float[] hole, Func<int, bool> usable, int soft)
    {
        int w = s.Width, h = s.Height, n = w * h;
        var c = new float[n * 3]; var known = new float[n];
        for (int i = 0; i < n; i++)
        {
            if (hole[i] > 0 || !usable(i)) continue;
            known[i] = 1;
            for (int q = 0; q < 3; q++) c[i * 3 + q] = s.Rgba[i * 4 + q];
        }
        Inpaint.Fill(c, known, w, h);
        for (int q = 0; q < 3; q++)
        {
            var one = new float[n];
            for (int i = 0; i < n; i++) one[i] = c[i * 3 + q];
            one = AutoDevelop.Mean(one, w, h, soft);
            for (int i = 0; i < n; i++) c[i * 3 + q] = one[i];
        }
        return c;
    }

    /// <summary>Vùng trán và má gần tóc, chừa mắt, lông mày, mũi, miệng, tai.</summary>
    static bool OnFace(int x, int y, (float x, float y)[] m, float cx, float top, float bw, float bh, float u)
    {
        float eyeY = (m[0].y + m[1].y) / 2, mouthY = (m[3].y + m[4].y) / 2;
        if (MathF.Abs(x - cx) > bw * 0.52f || y < top - bh * 0.4f || y > mouthY) return false;
        float e = u * 0.17f;
        for (int j = 0; j < 2; j++)
        {
            float ex = (x - m[j].x) / (e * 1.25f), ey = (y - (m[j].y - e * 0.45f)) / (e * 0.92f);
            if (ex * ex + ey * ey < 1) return false;
        }
        return !(y > eyeY - u * 0.05f && MathF.Abs(x - m[2].x) < u * 0.24f);
    }

    /// <summary>Giữ các nét mảnh, dài, xuất phát từ gần khối tóc; bỏ đốm lẻ và mảng đặc.</summary>
    static bool[] Threads(bool[] on, float[] far, int w, int h, float minLength, float maxStart, float[]? like = null)
    {
        var keep = new bool[on.Length]; var seen = new bool[on.Length];
        var stack = new Stack<int>(); var part = new List<int>();
        for (int s = 0; s < on.Length; s++)
        {
            if (!on[s] || seen[s]) continue;
            part.Clear(); stack.Push(s); seen[s] = true;
            int lx = w, hx = 0, ly = h, hy = 0; float near = float.MaxValue; int alike = 0;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                part.Add(i); near = Math.Min(near, far[i]); if (like == null || like[i] > 0.3f) alike++;
                lx = Math.Min(lx, x); hx = Math.Max(hx, x); ly = Math.Min(ly, y); hy = Math.Max(hy, y);
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    int j = yy * w + xx;
                    if (on[j] && !seen[j]) { seen[j] = true; stack.Push(j); }
                }
            }
            float length = MathF.Sqrt((hx - lx) * (hx - lx) + (hy - ly) * (hy - ly));
            if (near <= maxStart && length >= minLength && alike >= part.Count * 0.12f) foreach (int i in part) keep[i] = true;
        }
        return keep;
    }

    static float[][] Segment(PixelImage s, Func<float[], float[]> net)
    {
        const int N = ModelSize;
        var small = s.Resized(N, N);
        var t = new float[N * N * 3];
        for (int i = 0; i < N * N; i++) for (int c = 0; c < 3; c++) t[i * 3 + c] = small.Rgba[i * 4 + c] / 255f;
        var o = net(t);
        if (o.Length != N * N * Classes) throw new InvalidOperationException("Mô hình tách tóc trả về kết quả không đúng cỡ.");
        for (int i = 0; i < N * N; i++)
        {
            float top = float.MinValue, sum = 0;
            for (int c = 0; c < Classes; c++) top = Math.Max(top, o[i * Classes + c]);
            for (int c = 0; c < Classes; c++) sum += o[i * Classes + c] = MathF.Exp(o[i * Classes + c] - top);
            for (int c = 0; c < Classes; c++) o[i * Classes + c] /= sum;
        }
        int w = s.Width, h = s.Height;
        var p = new float[Classes][];
        for (int c = 0; c < Classes; c++) p[c] = new float[w * h];
        Parallel.For(0, h, y =>
        {
            float fy = Math.Clamp((y + 0.5f) * N / h - 0.5f, 0, N - 1.001f); int ya = (int)fy; float ty = fy - ya;
            for (int x = 0; x < w; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * N / w - 0.5f, 0, N - 1.001f); int xa = (int)fx; float tx = fx - xa;
                int q = (ya * N + xa) * Classes, b = q + N * Classes;
                for (int c = 0; c < Classes; c++)
                    p[c][y * w + x] = (o[q + c] * (1 - tx) + o[q + Classes + c] * tx) * (1 - ty) + (o[b + c] * (1 - tx) + o[b + Classes + c] * tx) * ty;
            }
        });
        return p;
    }

    /// <summary>Độ nổi của nét mảnh hơn 2r, cả sáng lẫn tối so với xung quanh.</summary>
    static float[] Thin(float[] v, int w, int h, int r)
    {
        float[] up = AutoDevelop.MinFilter(Max(v, w, h, r), w, h, r), down = Max(AutoDevelop.MinFilter(v, w, h, r), w, h, r);
        var d = new float[v.Length];
        for (int i = 0; i < d.Length; i++) d[i] = Math.Max(up[i] - v[i], v[i] - down[i]);
        return d;
    }

    /// <summary>Khoảng cách (điểm ảnh) tới vùng có giá trị lớn hơn 0.</summary>
    static float[] Distance(float[] m, int w, int h)
    {
        const float D = 1.414f;
        var d = new float[m.Length];
        for (int i = 0; i < d.Length; i++) d[i] = m[i] > 0 ? 0 : 1e6f;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; float v = d[i];
            if (x > 0) v = Math.Min(v, d[i - 1] + 1);
            if (y > 0) { v = Math.Min(v, d[i - w] + 1); if (x > 0) v = Math.Min(v, d[i - w - 1] + D); if (x < w - 1) v = Math.Min(v, d[i - w + 1] + D); }
            d[i] = v;
        }
        for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--)
        {
            int i = y * w + x; float v = d[i];
            if (x < w - 1) v = Math.Min(v, d[i + 1] + 1);
            if (y < h - 1) { v = Math.Min(v, d[i + w] + 1); if (x > 0) v = Math.Min(v, d[i + w - 1] + D); if (x < w - 1) v = Math.Min(v, d[i + w + 1] + D); }
            d[i] = v;
        }
        return d;
    }

    static float[] Max(float[] s, int w, int h, int r)
    {
        var t = new float[s.Length];
        for (int i = 0; i < t.Length; i++) t[i] = -s[i];
        t = AutoDevelop.MinFilter(t, w, h, r);
        for (int i = 0; i < t.Length; i++) t[i] = -t[i];
        return t;
    }

    static float[] Neg(float[] a, float[] b)
    {
        var d = new float[a.Length];
        for (int i = 0; i < d.Length; i++) d[i] = a[i] - b[i];
        return d;
    }

    /// <summary>Dán phần đã lấp trở lại ảnh gốc (phóng lên nếu đã làm ở cỡ nhỏ), thêm hạt giống nền để chỗ lấp không bị nhẵn.</summary>
    static void Paste(PixelImage img, int x0, int y0, PixelImage roi, PixelImage s, float[] a, float[] fill)
    {
        int w = s.Width, h = s.Height, rw = roi.Width, rh = roi.Height, W = img.Width;
        float sigma = (float)Math.Min(SceneAdvisor.EstimateNoise(roi), 4.0);
        byte[] d = img.Rgba;
        Parallel.For(0, rh, y =>
        {
            float fy = Math.Clamp((y + 0.5f) * h / rh - 0.5f, 0, h - 1); int ya = (int)fy, yb = Math.Min(ya + 1, h - 1); float ty = fy - ya;
            for (int x = 0; x < rw; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * w / rw - 0.5f, 0, w - 1); int xa = (int)fx, xb = Math.Min(xa + 1, w - 1); float tx = fx - xa;
                int p00 = ya * w + xa, p01 = ya * w + xb, p10 = yb * w + xa, p11 = yb * w + xb;
                float w00 = (1 - tx) * (1 - ty), w01 = tx * (1 - ty), w10 = (1 - tx) * ty, w11 = tx * ty;
                float m = a[p00] * w00 + a[p01] * w01 + a[p10] * w10 + a[p11] * w11;
                if (m < 0.004f) continue;
                int o = ((y0 + y) * W + x0 + x) * 4;
                float grain = sigma > 0.3f ? Inpaint.Noise(o) * sigma : 0;
                for (int c = 0; c < 3; c++)
                {
                    float v = fill[p00 * 3 + c] * w00 + fill[p01 * 3 + c] * w01 + fill[p10 * 3 + c] * w10 + fill[p11 * 3 + c] * w11 + grain;
                    d[o + c] = (byte)Math.Clamp(d[o + c] + (v - d[o + c]) * m + 0.5f, 0f, 255f);
                }
            }
        });
    }
}

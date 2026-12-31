namespace Snapo.Core;

/// <summary>
/// Bộ "tráng ảnh" của chế độ tự động. Khác với phong cách (đổi tông cả ảnh như nhau), bước này chỉnh theo từng vùng:
/// tách ảnh thành nền sáng (giữ cạnh) và chi tiết, nâng / hạ nền sáng rồi trả chi tiết lại nên vùng tối sáng lên mà không bệt,
/// không có quầng sáng quanh vật. Độ sáng đổi bằng cách nhân đều ba kênh nên không làm lệch màu.
/// Bản đồ vùng được tính ở cỡ nhỏ cố định nên ảnh xem trước và ảnh xuất ra giống nhau.
/// </summary>
public static class AutoDevelop
{
    const int MapSide = 640;
    // kênh của bản đồ: hệ số nền (a, b), cấu trúc (a, b), màn sương (a, b), bầu trời (a, b), bù sáng mặt (EV), mức giữ da, độ xanh của trời
    const int Ch = 11;

    public static PixelImage Apply(PixelImage src, AutoPlan plan, IReadOnlyList<FaceBox>? faces = null)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(plan);
        int w = src.Width, h = src.Height;
        var g = plan.Grade;
        var (gr, gg, gb) = WhiteGains(g.Temperature, g.Tint);
        var curve = new ToneCurve(plan);
        float[] map = BuildMap(src, plan, faces, gr, gg, gb, out int mw, out int mh);

        float kStruct = 1f + 1.6f * (float)g.Clarity, kTex = 1f + 0.7f * (float)g.Clarity;
        float vib = (float)g.Vibrance, sat = (float)g.Saturation, skyK = (float)plan.Sky, warm = (float)plan.WarmLight, focus = (float)plan.Focus;
        var (fx, fy) = Center(faces);
        byte[] s = src.Rgba;
        var d = new byte[s.Length];
        Parallel.For(0, h, y =>
        {
            Span<float> m = stackalloc float[Ch];
            float my = Math.Clamp((y + 0.5f) * mh / h - 0.5f, 0, mh - 1);
            int y0 = (int)my, y1 = Math.Min(y0 + 1, mh - 1); float ty = my - y0;
            float ny = (y + 0.5f) / h;
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                float mx = Math.Clamp((x + 0.5f) * mw / w - 0.5f, 0, mw - 1);
                int x0 = (int)mx, x1 = Math.Min(x0 + 1, mw - 1); float tx = mx - x0;
                int p00 = (y0 * mw + x0) * Ch, p01 = (y0 * mw + x1) * Ch, p10 = (y1 * mw + x0) * Ch, p11 = (y1 * mw + x1) * Ch;
                float w00 = (1 - tx) * (1 - ty), w01 = tx * (1 - ty), w10 = (1 - tx) * ty, w11 = tx * ty;
                for (int c = 0; c < Ch; c++) m[c] = map[p00 + c] * w00 + map[p01 + c] * w01 + map[p10 + c] * w10 + map[p11 + c] * w11;

                float r = s[i] / 255f * gr, gn = s[i + 1] / 255f * gg, b = s[i + 2] / 255f * gb;
                float l = Luma(r, gn, b);
                float bas = Math.Clamp(m[0] * l + m[1], 0f, 1.05f), mid = m[2] * l + m[3];
                float sky = Math.Clamp(m[6] * l + m[7], 0f, 1f) * skyK;
                float veil = Math.Clamp(m[4] * l + m[5], 0f, 0.7f);
                if (veil > 0)
                {
                    float q = 1f / (1f - veil);
                    r = (r - veil) * q; gn = (gn - veil) * q; b = (b - veil) * q;
                    l = (l - veil) * q; bas = Math.Max(0f, (bas - veil) * q); mid = (mid - veil) * q;
                }
                float skin = m[9], skyBlue = 0;

                // ---- ánh sáng ----
                float tb = curve.Map(bas);
                float ev = m[8] * (1f - Smooth(0.60f, 0.92f, tb));
                if (focus > 0)
                {
                    float dx = (x + 0.5f) / w - fx, dy = ny - fy;
                    ev += focus * (0.16f - 0.62f * Smooth(0.10f, 0.95f, MathF.Sqrt(dx * dx + dy * dy)));
                }
                if (ev != 0) tb = ev > 0 ? 1f - MathF.Pow(1f - Math.Min(tb, 1f), MathF.Pow(2f, ev)) : tb * MathF.Pow(2f, ev);
                if (sky > 0)
                {
                    // trời còn màu / mây thì đậm lại, càng lên cao càng đậm; trời đã cháy trắng thì để nguyên cho khỏi xám
                    float alive = 1f - Smooth(0.80f, 0.99f, bas), blue = m[10];
                    skyBlue = sky * blue;
                    tb *= 1f - sky * (0.06f * alive + blue * (0.16f + 0.20f * (1f - Smooth(0f, 0.6f, ny))));
                }
                float gain = Math.Clamp((tb + 0.004f) / (bas + 0.004f), 0.25f, 5f);
                float dGain = Math.Clamp(gain, 0.75f, 2.4f);
                float ks = (kStruct - 1f) * (1f - 0.8f * skin) + 1f + 0.7f * sky, kt = (kTex - 1f) * (1f - skin) + 1f;
                float st = mid - bas, big = st / 0.07f;
                ks = ks > 1f ? 1f + (ks - 1f) / (1f + big * big) : ks;   // chênh lớn là cạnh vật, không phải vân: khuếch đại sẽ thành quầng sáng
                float l2 = tb + dGain * (ks * st + kt * (l - mid));
                l2 = l2 < 0.35f * l * gain ? 0.35f * l * gain : l2;   // chi tiết tối không bị dìm thành đen bệt
                if (l2 > 0.94f) l2 = 0.94f + 0.06f * MathF.Tanh((l2 - 0.94f) / 0.06f);
                float ratio = Math.Min((l2 + 0.002f) / (Math.Max(l, 0f) + 0.002f), 6f);
                r *= ratio; gn *= ratio; b *= ratio;
                float lum = Luma(r, gn, b);

                // ---- màu ----
                float hi = Math.Max(r, Math.Max(gn, b)), lo = Math.Min(r, Math.Min(gn, b));
                float cs = hi > 1e-4f ? Math.Clamp((hi - lo) / hi, 0f, 1f) : 0f;
                // tông da / gỗ (đỏ cam) tăng ít hơn để mặt không bị cam gắt
                float skinHue = r >= gn && gn >= b && hi > lo ? 1f - Math.Clamp(MathF.Abs((gn - b) / (hi - lo) - 0.45f) / 0.45f, 0f, 1f) : 0f;
                float boost = (vib * (1f - cs) * (1f - 0.45f * skinHue) + sat * (1f - cs)) * (1f - 0.7f * skin) + 0.75f * sky * (1f - cs);
                if (ratio > 1.3f) boost -= 0.10f * Math.Min(1.5f, MathF.Log2(ratio / 1.3f)) * Smooth(0.35f, 0.8f, cs);   // vùng tối được nâng: màu đậm sẵn dễ thành chói
                float k = Math.Max(0f, 1f + boost);
                r = lum + (r - lum) * k; gn = lum + (gn - lum) * k; b = lum + (b - lum) * k;
                if (skyBlue > 0) { r *= 1f - 0.45f * skyBlue; gn *= 1f - 0.10f * skyBlue; }   // xanh trời sâu hơn thay vì xám đi
                if (warm > 0)
                {
                    // nắng ấm: chỉ ở vùng sáng vừa và đã có màu, chừa bầu trời và vật màu trắng
                    float t = warm * Smooth(0.15f, 0.60f, lum) * (1f - Math.Min(1f, sky / Math.Max(skyK, 0.01f))) * Smooth(0.06f, 0.25f, cs) * (1f - 0.5f * skin);
                    if (b > r) t *= 0.1f;
                    r *= 1f + 0.09f * t; gn *= 1f + 0.02f * t; b *= 1f - 0.22f * t;
                }

                // vượt trần: kéo về phía xám cùng độ sáng thay vì cắt từng kênh (cắt kênh làm lệch màu)
                hi = Math.Max(r, Math.Max(gn, b)); lo = Math.Min(r, Math.Min(gn, b)); lum = Math.Clamp(Luma(r, gn, b), 0f, 1f);
                if (hi > 1f && hi > lum) { float q = (1f - lum) / (hi - lum); r = lum + (r - lum) * q; gn = lum + (gn - lum) * q; b = lum + (b - lum) * q; }
                if (lo < 0f && lum > lo) { float q = lum / (lum - lo); r = lum + (r - lum) * q; gn = lum + (gn - lum) * q; b = lum + (b - lum) * q; }
                d[i] = B(r); d[i + 1] = B(gn); d[i + 2] = B(b); d[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, d);
    }

    /// <summary>Hệ số ba kênh của cân bằng trắng, chuẩn hóa để không đổi độ sáng chung.</summary>
    internal static (float r, float g, float b) WhiteGains(double temperature, double tint)
    {
        double r = (1 + 0.22 * temperature) * (1 + 0.05 * tint), g = 1 - 0.14 * tint, b = (1 - 0.22 * temperature) * (1 + 0.05 * tint);
        double l = 0.299 * r + 0.587 * g + 0.114 * b;
        return ((float)(r / l), (float)(g / l), (float)(b / l));
    }

    /// <summary>Đường cong sáng áp lên nền: điểm đen / trắng, phơi sáng không cháy, nâng vùng tối, tương phản.</summary>
    internal readonly struct ToneCurve
    {
        readonly float _black, _white, _ev, _fill, _s;
        public ToneCurve(AutoPlan p)
        {
            _black = (float)p.Black; _white = (float)p.White;
            _ev = (float)p.Grade.Exposure * 1.5f; _fill = 1.5f * (float)p.FillLight; _s = (float)p.Grade.Contrast;
        }

        public float Map(float x)
        {
            x = Math.Clamp((x - _black) / Math.Max(_white - _black, 0.2f), 0f, 1f);
            if (_fill > 0) x *= MathF.Pow(2f, _fill * (1f - Smooth(0.02f, 0.62f, x)));
            if (_ev > 0) x = 1f - MathF.Pow(1f - x, MathF.Pow(2f, _ev));
            else if (_ev < 0) x = MathF.Pow(x, MathF.Pow(2f, -_ev));
            return x + (x * x * (3f - 2f * x) - x) * (x < 0.5f ? _s * 0.55f : _s);   // vùng tối dìm ít hơn để tóc, áo sẫm còn chi tiết
        }
    }

    static (float x, float y) Center(IReadOnlyList<FaceBox>? faces)
    {
        if (faces is not { Count: > 0 }) return (0.5f, 0.52f);
        float x = 0, y = 0, a = 0;
        foreach (var f in faces) { float k = f.W * f.H; x += (f.X + f.W / 2) * k; y += (f.Y + f.H) * k; a += k; }
        return (Math.Clamp(x / a, 0.25f, 0.75f), Math.Clamp(y / a, 0.3f, 0.7f));
    }

    static float[] BuildMap(PixelImage src, AutoPlan plan, IReadOnlyList<FaceBox>? faces, float gr, float gg, float gb, out int mw, out int mh)
    {
        var s = src.Downscale(MapSide);
        int w = mw = s.Width, h = mh = s.Height, n = w * h, side = Math.Max(w, h);
        byte[] p = s.Rgba;
        var l = new float[n]; var dark = new float[n];
        for (int i = 0; i < n; i++)
        {
            float r = p[i * 4] / 255f * gr, g = p[i * 4 + 1] / 255f * gg, b = p[i * 4 + 2] / 255f * gb;
            l[i] = Luma(r, g, b); dark[i] = Math.Min(r, Math.Min(g, b));
        }
        var map = new float[n * Ch];
        void Put(int c, (float[] a, float[] b) q) { for (int i = 0; i < n; i++) { map[i * Ch + c] = q.a[i]; map[i * Ch + c + 1] = q.b[i]; } }

        Put(0, Guided(l, l, w, h, Math.Max(4, side / 18), 0.002f));
        Put(2, Guided(l, l, w, h, Math.Max(1, side / 160), 0.0016f));
        if (plan.Dehaze > 0)
        {
            // màn sương: phần sáng trắng phủ đều (kênh tối nhất trong vùng lân cận), bám theo cạnh thật của ảnh
            int rv = Math.Max(2, side / 70);
            var v = MinFilter(dark, w, h, rv);
            // giãn lại đúng bán kính đã co để mép vùng sương trùng với mép vật, không để lại viền sáng
            for (int i = 0; i < n; i++) v[i] = -v[i];
            v = MinFilter(v, w, h, rv);
            for (int i = 0; i < n; i++) v[i] = -v[i];
            float k = (float)plan.Dehaze;
            for (int i = 0; i < n; i++) v[i] = k * Math.Clamp(v[i] - 0.03f, 0f, 0.9f) * (1f - 0.55f * Smooth(0.55f, 0.9f, v[i]));
            Put(4, Guided(l, v, w, h, Math.Max(4, side / 24), 0.001f));
        }
        if (plan.Sky > 0 && SkyTool.DetectMask(s, out _, out _) is { } skyMask)
        {
            var k = new float[n];
            // mặt nạ gốc hụt vài điểm ở chân trời: nới ra rồi để guided filter kéo về đúng cạnh sáng tối, nếu không sẽ lộ dải sáng sát núi
            for (int i = 0; i < n; i++) k[i] = -Smooth(0.10f, 0.55f, skyMask[i] / 255f);
            k = MinFilter(k, w, h, Math.Max(1, side / 160));
            for (int i = 0; i < n; i++) k[i] = -k[i];
            Put(6, Guided(l, k, w, h, Math.Max(3, side / 40), 0.0006f));
            // độ xanh lấy trung bình trong vùng trời: đo từng điểm sẽ khuếch đại các ô nén màu của JPEG thành mảng vuông
            var bl = new float[n];
            for (int i = 0; i < n; i++)
            {
                float r = p[i * 4] / 255f * gr, b = p[i * 4 + 2] / 255f * gb;
                bl[i] = k[i] * Smooth(0.08f, 0.35f, (b - r) / Math.Max(b, 0.05f));
            }
            int rb = Math.Max(3, side / 40);
            var num = Mean(Mean(bl, w, h, rb), w, h, rb); var den = Mean(Mean(k, w, h, rb), w, h, rb);
            for (int i = 0; i < n; i++) map[i * Ch + 10] = num[i] / Math.Max(den[i], 1e-3f);
        }
        if (faces != null)
            foreach (var f in faces)
            {
                float cx = (f.X + f.W / 2) * w, cy = (f.Y + f.H / 2) * h, rx = f.W * w * 0.62f, ry = f.H * h * 0.62f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (x - cx) / rx, dy = (y - cy) / ry, q = dx * dx + dy * dy;
                        int o = (y * w + x) * Ch;
                        if (q < 2.2f) map[o + 9] = Math.Max(map[o + 9], 1f - Smooth(0.7f, 2.2f, q));
                        // ánh sáng mặt lan rộng dần ra vai, tóc để không lộ vòng sáng
                        if (plan.FaceLight > 0) map[o + 8] = Math.Max(map[o + 8], (float)plan.FaceLight * MathF.Exp(-0.28f * q));
                    }
            }
        return map;
    }

    /// <summary>Guided filter: trả về hệ số (a, b) sao cho kết quả mượt = a * guide + b, vẫn bám cạnh của guide.</summary>
    static (float[] a, float[] b) Guided(float[] guide, float[] p, int w, int h, int r, float eps)
    {
        int n = w * h;
        var gp = new float[n]; var g2 = new float[n];
        for (int i = 0; i < n; i++) { gp[i] = guide[i] * p[i]; g2[i] = guide[i] * guide[i]; }
        var mg = Mean(guide, w, h, r); var mp = Mean(p, w, h, r); gp = Mean(gp, w, h, r); g2 = Mean(g2, w, h, r);
        var a = new float[n]; var b = new float[n];
        for (int i = 0; i < n; i++)
        {
            a[i] = (gp[i] - mg[i] * mp[i]) / (Math.Max(0f, g2[i] - mg[i] * mg[i]) + eps);
            b[i] = mp[i] - a[i] * mg[i];
        }
        return (Mean(a, w, h, r), Mean(b, w, h, r));
    }

    /// <summary>Trung bình trong ô vuông bán kính r (cắt ở biên), thời gian không phụ thuộc r.</summary>
    internal static float[] Mean(float[] s, int w, int h, int r)
    {
        var t = new float[s.Length]; var d = new float[s.Length];
        Parallel.For(0, h, y =>
        {
            int row = y * w; double sum = 0; int cnt = 0;
            for (int k = 0; k < Math.Min(r, w); k++) { sum += s[row + k]; cnt++; }
            for (int x = 0; x < w; x++)
            {
                if (x + r < w) { sum += s[row + x + r]; cnt++; }
                if (x - r - 1 >= 0) { sum -= s[row + x - r - 1]; cnt--; }
                t[row + x] = (float)(sum / cnt);
            }
        });
        Parallel.For(0, w, x =>
        {
            double sum = 0; int cnt = 0;
            for (int k = 0; k < Math.Min(r, h); k++) { sum += t[k * w + x]; cnt++; }
            for (int y = 0; y < h; y++)
            {
                if (y + r < h) { sum += t[(y + r) * w + x]; cnt++; }
                if (y - r - 1 >= 0) { sum -= t[(y - r - 1) * w + x]; cnt--; }
                d[y * w + x] = (float)(sum / cnt);
            }
        });
        return d;
    }

    internal static float[] MinFilter(float[] s, int w, int h, int r)
    {
        var t = new float[s.Length]; var d = new float[s.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float m = float.MaxValue;
                for (int k = Math.Max(0, x - r); k <= Math.Min(w - 1, x + r); k++) m = Math.Min(m, s[y * w + k]);
                t[y * w + x] = m;
            }
        });
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float m = float.MaxValue;
                for (int k = Math.Max(0, y - r); k <= Math.Min(h - 1, y + r); k++) m = Math.Min(m, t[k * w + x]);
                d[y * w + x] = m;
            }
        });
        return d;
    }

    static float Luma(float r, float g, float b) => 0.299f * r + 0.587f * g + 0.114f * b;
    static byte B(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
    internal static float Smooth(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

namespace Snapo.Core;

/// <summary>
/// Làm đẹp da trong khuôn mặt đã tìm thấy, theo cách "tách tần số" của thợ chỉnh ảnh: chỉ san phẳng các mảng loang
/// cỡ vết mụn / vết thâm, giữ lại vân da nhỏ và khối sáng tối của mặt. Mắt, lông mày, mũi, miệng, tóc được chừa ra.
/// </summary>
public static class FaceRetouch
{
    const int WorkFace = 220;   // bề rộng khuôn mặt (điểm ảnh) khi tính phần cần sửa; phần sửa vốn mượt nên phóng lên không mất nét

    public static PixelImage Apply(PixelImage src, IReadOnlyList<FaceBox>? faces, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (faces is not { Count: > 0 } || strength < 0.01) return src;
        PixelImage? dst = null;
        foreach (var f in faces)
        {
            if (f.W * src.Width < 48 || f.Points.Length < 5) continue;   // mặt quá nhỏ: không thấy khác, chỉ thêm rủi ro
            dst ??= src.Clone();
            One(dst, f, (float)strength);
        }
        return dst ?? src;
    }

    static void One(PixelImage img, FaceBox f, float strength)
    {
        int W = img.Width, H = img.Height;
        int x0 = Math.Clamp((int)((f.X - f.W * 0.25f) * W), 0, W - 1), x1 = Math.Clamp((int)((f.X + f.W * 1.25f) * W), x0 + 1, W);
        int y0 = Math.Clamp((int)((f.Y - f.H * 0.15f) * H), 0, H - 1), y1 = Math.Clamp((int)((f.Y + f.H * 1.12f) * H), y0 + 1, H);
        var roi = img.Crop(x0, y0, x1 - x0, y1 - y0);
        double k = Math.Min(1.0, WorkFace / (f.W * W));
        var s = roi.Downscale(Math.Max(16, (int)Math.Round(Math.Max(roi.Width, roi.Height) * k)));
        int w = s.Width, h = s.Height, n = w * h;
        float face = f.W * W * w / roi.Width;   // bề rộng mặt trong ảnh làm việc
        float faceH = f.H * H * h / roi.Height;
        (float x, float y) At((float X, float Y) p) => ((p.X * W - x0) * w / roi.Width, (p.Y * H - y0) * h / roi.Height);

        var ch = new float[3][];
        for (int c = 0; c < 3; c++) { ch[c] = new float[n]; for (int i = 0; i < n; i++) ch[c][i] = s.Rgba[i * 4 + c]; }

        var pts = f.Points.Select(At).ToArray();
        float cx = (f.X * W + f.W * W / 2 - x0) * w / roi.Width, cy = (f.Y * H + f.H * H / 2 - y0) * h / roi.Height;

        // màu da chuẩn: trung vị của vùng giữa mặt (má, mũi, trán dưới)
        var ls = new List<float>(); var us = new List<float>(); var vs = new List<float>();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float dx = (x - cx) / (face * 0.32f), dy = (y - cy) / (faceH * 0.30f);
            if (dx * dx + dy * dy > 1) continue;
            int i = y * w + x; float r = ch[0][i], g = ch[1][i], b = ch[2][i], l = 0.299f * r + 0.587f * g + 0.114f * b;
            ls.Add(l); us.Add((r - g) / (l + 8)); vs.Add((g - b) / (l + 8));
        }
        if (ls.Count < 50) return;
        ls.Sort(); us.Sort(); vs.Sort();
        float ml = ls[ls.Count / 2], mu = us[us.Count / 2], mv = vs[vs.Count / 2];

        // mặt nạ da: trong khuôn mặt, đúng màu da, không quá tối so với da
        var mask = new float[n];
        float eye = face * 0.17f;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x; float r = ch[0][i], g = ch[1][i], b = ch[2][i], l = 0.299f * r + 0.587f * g + 0.114f * b;
            float dx = (x - cx) / (face * 0.60f), dy = (y - cy) / (faceH * 0.58f);
            float m = 1f - AutoDevelop.Smooth(0.75f, 1.15f, dx * dx + dy * dy);
            float du = (r - g) / (l + 8) - mu, dv = (g - b) / (l + 8) - mv;
            m *= 1f - AutoDevelop.Smooth(0.16f, 0.36f, MathF.Sqrt(du * du * 0.5f + dv * dv));
            m *= AutoDevelop.Smooth(0.38f, 0.62f, l / Math.Max(ml, 1f));
            for (int e = 0; e < 2; e++)
            {
                // mắt và lông mày: vùng bầu dục kéo lên phía trên mắt
                float ex = (x - pts[e].x) / (eye * 1.15f), ey = (y - (pts[e].y - eye * 0.35f)) / (eye * 0.95f);
                m *= AutoDevelop.Smooth(0.75f, 1.35f, ex * ex + ey * ey);
            }
            {
                float nx = (x - pts[2].x) / (face * 0.17f), nyy = (y - pts[2].y - face * 0.03f) / (face * 0.10f);
                m *= AutoDevelop.Smooth(0.7f, 1.4f, nx * nx + nyy * nyy);   // cánh mũi, lỗ mũi
                float mxx = (pts[3].x + pts[4].x) / 2, myy = (pts[3].y + pts[4].y) / 2, half = Math.Max(MathF.Abs(pts[4].x - pts[3].x) / 2, face * 0.12f);
                float qx = (x - mxx) / (half * 1.45f), qy = (y - myy) / (face * 0.17f);
                m *= AutoDevelop.Smooth(0.75f, 1.35f, qx * qx + qy * qy);
            }
            mask[i] = m;
        }
        mask = AutoDevelop.Mean(mask, w, h, Math.Max(1, (int)(face / 90)));

        // Vết sẫm nhỏ được lấp bằng phép "đóng" (giãn rồi co) trên từng kênh: chỗ tối hẹp hơn 2r biến mất, còn mảng bóng lớn,
        // viền hàm, khối mũi giữ nguyên. Mụn đỏ là chỗ kênh lục và lam tối hơn xung quanh nên cũng được lấp, hết cả đỏ.
        int rs = Math.Max(1, (int)Math.Round(face / 170)), rl = Math.Max(2, (int)Math.Round(face / 26)), rc = Math.Max(2, (int)Math.Round(face / 17));
        var weight = new float[n]; for (int i = 0; i < n; i++) weight[i] = mask[i] * mask[i] + 1e-3f;
        float[] Local(float[] c, int r)
        {
            // trung bình chỉ lấy trong vùng da nên tóc, mắt, nền không lem vào
            var num = new float[n]; for (int i = 0; i < n; i++) num[i] = c[i] * weight[i];
            var a = AutoDevelop.Mean(AutoDevelop.Mean(num, w, h, r), w, h, r); var b = AutoDevelop.Mean(AutoDevelop.Mean(weight, w, h, r), w, h, r);
            for (int i = 0; i < n; i++) a[i] /= b[i];
            return a;
        }
        var fix = new float[n * 3]; var gap = new float[n * 3]; var soft = new float[n * 3];
        for (int c = 0; c < 3; c++)
        {
            float[] fine = Local(ch[c], rs), wide = Local(ch[c], rl);
            var t = new float[n];
            for (int i = 0; i < n; i++) t[i] = mask[i] > 0.25f ? -fine[i] : 0f;
            t = AutoDevelop.MinFilter(t, w, h, rc);                                     // giãn (max)
            for (int i = 0; i < n; i++) t[i] = mask[i] > 0.25f ? -t[i] : 255f;
            t = AutoDevelop.MinFilter(t, w, h, rc);                                     // co (min)
            for (int i = 0; i < n; i++) if (t[i] > 254f) t[i] = fine[i];
            var closed = Local(t, Math.Max(1, rc / 3));
            for (int i = 0; i < n; i++)
            {
                gap[i * 3 + c] = Math.Max(0f, closed[i] - fine[i] - 2.5f);   // 2,5 mức: vân da bình thường, bỏ qua
                soft[i * 3 + c] = wide[i] - fine[i];
            }
        }
        float k1 = Math.Min(1f, strength * 1.25f);
        // sát viền hàm, cánh mũi, chân tóc thì dải bóng hẹp cũng giống vết sẫm: giảm lấp dần khi ra gần mép
        var inner = AutoDevelop.Mean(AutoDevelop.MinFilter(mask, w, h, Math.Max(1, rc * 2 / 3)), w, h, Math.Max(1, rc / 2));
        for (int i = 0; i < n; i++)
        {
            if (mask[i] < 0.01f) continue;
            int j = i * 3;
            float l = 0.299f * ch[0][i] + 0.587f * ch[1][i] + 0.114f * ch[2][i] + 8f;
            float gl = 0.299f * gap[j] + 0.587f * gap[j + 1] + 0.114f * gap[j + 2], sl = MathF.Abs(0.299f * soft[j] + 0.587f * soft[j + 1] + 0.114f * soft[j + 2]);
            // mức sửa chung cho cả ba kênh, nếu không chỗ sửa dở sẽ đổi màu; quá đậm là nốt ruồi, lỗ mũi, sợi tóc: chừa ra
            float fill = k1 * AutoDevelop.Smooth(0.05f, 0.6f, inner[i]) * (1f - AutoDevelop.Smooth(0.25f, 0.50f, gl / l));
            float calm = strength * 0.45f * (1f - AutoDevelop.Smooth(0.06f, 0.16f, sl / l)) * (1f - Math.Min(1f, gl / 6f));
            for (int c = 0; c < 3; c++) fix[j + c] = mask[i] * (gap[j + c] * fill + soft[j + c] * calm);
        }

        byte[] d = img.Rgba;
        int rw = roi.Width, rh = roi.Height;
        Parallel.For(0, rh, y =>
        {
            float fy = Math.Clamp((y + 0.5f) * h / rh - 0.5f, 0, h - 1); int ya = (int)fy, yb = Math.Min(ya + 1, h - 1); float ty = fy - ya;
            for (int x = 0; x < rw; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * w / rw - 0.5f, 0, w - 1); int xa = (int)fx, xb = Math.Min(xa + 1, w - 1); float tx = fx - xa;
                int o = ((y0 + y) * W + x0 + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    float v = (fix[(ya * w + xa) * 3 + c] * (1 - tx) + fix[(ya * w + xb) * 3 + c] * tx) * (1 - ty)
                            + (fix[(yb * w + xa) * 3 + c] * (1 - tx) + fix[(yb * w + xb) * 3 + c] * tx) * ty;
                    if (v != 0) d[o + c] = (byte)Math.Clamp(d[o + c] + v + 0.5f, 0f, 255f);
                }
            }
        });
    }
}

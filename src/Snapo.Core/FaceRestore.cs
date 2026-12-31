namespace Snapo.Core;

/// <summary>
/// Phục hồi khuôn mặt nhỏ, mờ: xoay và phóng từng mặt về khung chuẩn 512x512 theo 5 điểm mốc, đưa qua mạng, rồi dán lại đúng chỗ
/// với viền mềm. Mặt vốn đã lớn và rõ thì bỏ qua vì mạng chỉ làm mất chi tiết thật.
/// </summary>
public static class FaceRestore
{
    public const int Size = 512;
    const int MaxFaces = 12;
    // vị trí chuẩn của mắt, mũi, khóe miệng trong khung 512 (bộ dữ liệu FFHQ), cùng thứ tự với FaceBox.Points
    static readonly (double X, double Y)[] Template = { (192.98, 239.95), (318.90, 240.19), (256.63, 314.02), (201.26, 371.41), (313.09, 371.15) };

    /// <summary>Phép đồng dạng: x' = A*x - B*y + Tx; y' = B*x + A*y + Ty (từ khung chuẩn sang ảnh).</summary>
    public readonly record struct Similarity(double A, double B, double Tx, double Ty)
    {
        public double Scale => Math.Sqrt(A * A + B * B);
        public (double X, double Y) Map(double x, double y) => (A * x - B * y + Tx, B * x + A * y + Ty);
        public (double X, double Y) Inverse(double x, double y)
        {
            double k = A * A + B * B, dx = x - Tx, dy = y - Ty;
            return ((A * dx + B * dy) / k, (A * dy - B * dx) / k);
        }
    }

    /// <summary>Tìm phép đồng dạng khớp nhất (bình phương tối thiểu) đưa điểm mốc chuẩn về điểm mốc của mặt trong ảnh w x h.</summary>
    public static Similarity Align(FaceBox face, int w, int h)
    {
        double mx = 0, my = 0, qx = 0, qy = 0;
        int n = Template.Length;
        for (int i = 0; i < n; i++) { mx += Template[i].X / n; my += Template[i].Y / n; qx += face.Points[i].X * w / n; qy += face.Points[i].Y * h / n; }
        double a = 0, b = 0, v = 0;
        for (int i = 0; i < n; i++)
        {
            double x = Template[i].X - mx, y = Template[i].Y - my, u = face.Points[i].X * w - qx, t = face.Points[i].Y * h - qy;
            a += x * u + y * t; b += x * t - y * u; v += x * x + y * y;
        }
        a /= v; b /= v;
        return new Similarity(a, b, qx - a * mx + b * my, qy - b * mx - a * my);
    }

    /// <summary>Mức áp dụng theo độ lớn của mặt: 1 khi mặt nhỏ hơn khung chuẩn, giảm dần về 0 khi mặt đã lớn gấp khoảng 1,8 lần.</summary>
    static float Weight(Similarity m)
    {
        double t = Math.Clamp((m.Scale - 1.1) / 0.7, 0, 1);
        return (float)(1 - t * t * (3 - 2 * t));
    }

    /// <summary>Các mặt đáng phục hồi, mặt lớn trước.</summary>
    public static IReadOnlyList<FaceBox> Pick(IReadOnlyList<FaceBox> faces, int w, int h) =>
        faces.Where(f => f.W * w >= 14 && Weight(Align(f, w, h)) > 0.05f).OrderByDescending(f => f.W * f.H).Take(MaxFaces).ToList();

    /// <param name="net">Nhận khung mặt RGB 512x512 (3 mặt phẳng, -1..1), trả về khung cùng kiểu.</param>
    public static PixelImage Apply(PixelImage src, IReadOnlyList<FaceBox> faces, Func<float[], float[]> net, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(net);
        int w = src.Width, h = src.Height;
        var pick = Pick(faces, w, h);
        if (pick.Count == 0) return src;
        var dst = src.Clone();
        int done = 0;
        foreach (var f in pick)
        {
            ct.ThrowIfCancellationRequested();
            var m = Align(f, w, h);
            var o = net(Extract(src, m));
            if (o.Length != 3 * Size * Size) throw new InvalidOperationException("Mô hình phục hồi khuôn mặt trả về kết quả không đúng cỡ.");
            Paste(dst, o, m, Weight(m));
            progress?.Report((double)++done / pick.Count);
        }
        return dst;
    }

    static float[] Extract(PixelImage src, Similarity m)
    {
        const int N = Size * Size;
        var t = new float[3 * N];
        int w = src.Width, h = src.Height, ss = Math.Clamp((int)Math.Ceiling(m.Scale), 1, 4);   // mặt lớn hơn khung: lấy nhiều mẫu để không răng cưa
        byte[] s = src.Rgba;
        Parallel.For(0, Size, y =>
        {
            for (int x = 0; x < Size; x++)
            {
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < ss; j++)
                    for (int i = 0; i < ss; i++)
                    {
                        var (u, v) = m.Map(x + (i + 0.5) / ss - 0.5, y + (j + 0.5) / ss - 0.5);
                        u = Math.Clamp(u, 0, w - 1); v = Math.Clamp(v, 0, h - 1);
                        int x0 = (int)u, y0 = (int)v, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
                        float fx = (float)(u - x0), fy = (float)(v - y0);
                        float w00 = (1 - fx) * (1 - fy), w01 = fx * (1 - fy), w10 = (1 - fx) * fy, w11 = fx * fy;
                        int p00 = (y0 * w + x0) * 4, p01 = (y0 * w + x1) * 4, p10 = (y1 * w + x0) * 4, p11 = (y1 * w + x1) * 4;
                        r += s[p00] * w00 + s[p01] * w01 + s[p10] * w10 + s[p11] * w11;
                        g += s[p00 + 1] * w00 + s[p01 + 1] * w01 + s[p10 + 1] * w10 + s[p11 + 1] * w11;
                        b += s[p00 + 2] * w00 + s[p01 + 2] * w01 + s[p10 + 2] * w10 + s[p11 + 2] * w11;
                    }
                float k = 1f / (ss * ss * 127.5f);
                int o = y * Size + x;
                t[o] = r * k - 1f; t[N + o] = g * k - 1f; t[2 * N + o] = b * k - 1f;
            }
        });
        return t;
    }

    static void Paste(PixelImage dst, float[] o, Similarity m, float weight)
    {
        const int N = Size * Size;
        int w = dst.Width, h = dst.Height;
        var corners = new[] { m.Map(0, 0), m.Map(Size, 0), m.Map(0, Size), m.Map(Size, Size) };
        int x0 = Math.Max(0, (int)corners.Min(c => c.X)), x1 = Math.Min(w - 1, (int)Math.Ceiling(corners.Max(c => c.X)));
        int y0 = Math.Max(0, (int)corners.Min(c => c.Y)), y1 = Math.Min(h - 1, (int)Math.Ceiling(corners.Max(c => c.Y)));
        int ss = Math.Clamp((int)Math.Ceiling(1 / m.Scale), 1, 6);   // mặt nhỏ: khung 512 bị thu lại nhiều, lấy trung bình cho mịn
        byte[] d = dst.Rgba;
        Parallel.For(y0, y1 + 1, y =>
        {
            for (int x = x0; x <= x1; x++)
            {
                var (cu, cv) = m.Inverse(x, y);
                // viền mềm: bầu dục phủ mặt, mờ dần trước khi chạm mép khung
                double ex = (cu - 256) / 236, ey = (cv - 262) / 246, q = Math.Sqrt(ex * ex + ey * ey);
                float a = weight * (float)Math.Clamp((1 - q) / 0.28, 0, 1);
                if (a <= 0) continue;
                a = a * a * (3 - 2 * a);
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < ss; j++)
                    for (int i = 0; i < ss; i++)
                    {
                        var (u, v) = m.Inverse(x + (i + 0.5) / ss - 0.5, y + (j + 0.5) / ss - 0.5);
                        u = Math.Clamp(u, 0, Size - 1.001); v = Math.Clamp(v, 0, Size - 1.001);
                        int ux = (int)u, vy = (int)v; float fx = (float)(u - ux), fy = (float)(v - vy);
                        int p = vy * Size + ux;
                        float w00 = (1 - fx) * (1 - fy), w01 = fx * (1 - fy), w10 = (1 - fx) * fy, w11 = fx * fy;
                        r += o[p] * w00 + o[p + 1] * w01 + o[p + Size] * w10 + o[p + Size + 1] * w11; p += N;
                        g += o[p] * w00 + o[p + 1] * w01 + o[p + Size] * w10 + o[p + Size + 1] * w11; p += N;
                        b += o[p] * w00 + o[p + 1] * w01 + o[p + Size] * w10 + o[p + Size + 1] * w11;
                    }
                float k = 127.5f / (ss * ss);
                int di = (y * w + x) * 4;
                d[di] = Mix(d[di], r * k + 127.5f, a); d[di + 1] = Mix(d[di + 1], g * k + 127.5f, a); d[di + 2] = Mix(d[di + 2], b * k + 127.5f, a);
            }
        });
    }

    static byte Mix(byte from, float to, float a) => (byte)Math.Clamp(from + (Math.Clamp(to, 0f, 255f) - from) * a + 0.5f, 0f, 255f);
}

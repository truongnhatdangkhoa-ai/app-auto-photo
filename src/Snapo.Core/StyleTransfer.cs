namespace Snapo.Core;

/// <summary>Đặc trưng màu (trung bình, độ lệch chuẩn trong không gian Lab) của một ảnh mẫu.</summary>
public sealed record StyleProfile(double MeanL, double StdL, double MeanA, double StdA, double MeanB, double StdB)
{
    public string Serialize() => FormattableString.Invariant($"{MeanL:F3};{StdL:F3};{MeanA:F3};{StdA:F3};{MeanB:F3};{StdB:F3}");

    public static StyleProfile? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(';');
        if (parts.Length != 6) return null;
        var v = new double[6];
        for (int i = 0; i < 6; i++)
            if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]))
                return null;
        return new StyleProfile(v[0], v[1], v[2], v[3], v[4], v[5]);
    }
}

/// <summary>Học phong cách màu từ một ảnh mẫu rồi áp lên ảnh khác (Reinhard color transfer trong Lab).</summary>
public static class StyleTransfer
{
    static readonly float[] SrgbToLinear = BuildLut();

    static float[] BuildLut()
    {
        var lut = new float[256];
        for (int i = 0; i < 256; i++)
        {
            double c = i / 255.0;
            lut[i] = (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
        }
        return lut;
    }

    static float F(float t) => t > 0.008856f ? MathF.Cbrt(t) : 7.787f * t + 16f / 116f;
    static float FInv(float t) => t > 0.206893f ? t * t * t : (t - 16f / 116f) / 7.787f;

    static void ToLab(byte r8, byte g8, byte b8, out float L, out float a, out float b)
    {
        float r = SrgbToLinear[r8], g = SrgbToLinear[g8], bl = SrgbToLinear[b8];
        float x = (0.4124f * r + 0.3576f * g + 0.1805f * bl) / 0.95047f;
        float y = 0.2126f * r + 0.7152f * g + 0.0722f * bl;
        float z = (0.0193f * r + 0.1192f * g + 0.9505f * bl) / 1.08883f;
        float fx = F(x), fy = F(y), fz = F(z);
        L = 116f * fy - 16f;
        a = 500f * (fx - fy);
        b = 200f * (fy - fz);
    }

    static byte Encode(float lin)
    {
        if (lin < 0) lin = 0; else if (lin > 1) lin = 1;
        float v = lin <= 0.0031308f ? 12.92f * lin : 1.055f * MathF.Pow(lin, 1f / 2.4f) - 0.055f;
        return (byte)(v * 255f + 0.5f);
    }

    static void FromLab(float L, float a, float b, out byte r8, out byte g8, out byte b8)
    {
        float fy = (L + 16f) / 116f, fx = fy + a / 500f, fz = fy - b / 200f;
        float x = FInv(fx) * 0.95047f, y = FInv(fy), z = FInv(fz) * 1.08883f;
        float r = 3.2406f * x - 1.5372f * y - 0.4986f * z;
        float g = -0.9689f * x + 1.8758f * y + 0.0415f * z;
        float bl = 0.0557f * x - 0.2040f * y + 1.0570f * z;
        r8 = Encode(r); g8 = Encode(g); b8 = Encode(bl);
    }

    public static StyleProfile Learn(PixelImage reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        int step = Math.Max(1, (int)Math.Sqrt(reference.Width * (long)reference.Height / 250_000.0));
        double sl = 0, sa = 0, sb = 0, ql = 0, qa = 0, qb = 0;
        long n = 0;
        byte[] p = reference.Rgba;
        for (int y = 0; y < reference.Height; y += step)
            for (int x = 0; x < reference.Width; x += step)
            {
                int i = (y * reference.Width + x) * 4;
                ToLab(p[i], p[i + 1], p[i + 2], out float L, out float a, out float b);
                sl += L; sa += a; sb += b;
                ql += L * L; qa += a * a; qb += b * b;
                n++;
            }
        double ml = sl / n, ma = sa / n, mb = sb / n;
        return new StyleProfile(ml, Std(ql, n, ml), ma, Std(qa, n, ma), mb, Std(qb, n, mb));
    }

    static double Std(double sumSq, long n, double mean) => Math.Sqrt(Math.Max(sumSq / n - mean * mean, 1e-6));

    public static PixelImage Apply(PixelImage src, StyleProfile target, double strength = 0.8)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(target);
        strength = Math.Clamp(strength, 0, 1);
        if (strength <= 0) return src.Clone();

        var own = Learn(src);
        float sL = (float)Math.Clamp(target.StdL / own.StdL, 0.6, 1.6);
        float sA = (float)Math.Clamp(target.StdA / own.StdA, 0.5, 2.0);
        float sB = (float)Math.Clamp(target.StdB / own.StdB, 0.5, 2.0);
        float oL = (float)own.MeanL, oA = (float)own.MeanA, oB = (float)own.MeanB;
        float tL = (float)target.MeanL, tA = (float)target.MeanA, tB = (float)target.MeanB;
        float k = (float)strength;

        int w = src.Width, h = src.Height;
        var dst = new byte[src.Rgba.Length];
        byte[] s = src.Rgba;
        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                ToLab(s[i], s[i + 1], s[i + 2], out float L, out float a, out float b);
                float nL = tL + (L - oL) * sL, nA = tA + (a - oA) * sA, nB = tB + (b - oB) * sB;
                nL = L + (nL - L) * k; nA = a + (nA - a) * k; nB = b + (nB - b) * k;
                if (nL < 0) nL = 0; else if (nL > 100) nL = 100;
                FromLab(nL, nA, nB, out dst[i], out dst[i + 1], out dst[i + 2]);
                dst[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, dst);
    }
}

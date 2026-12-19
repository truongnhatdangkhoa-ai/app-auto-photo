namespace Snapo.Core;

public sealed class ProcessOptions
{
    /// <summary>0 = ảnh gốc, 1 = áp dụng toàn bộ phong cách.</summary>
    public double Intensity { get; init; } = 1.0;
    /// <summary>Tự cân bằng sáng / màu trước khi áp phong cách.</summary>
    public bool AutoCorrect { get; init; } = true;
    public int GrainSeed { get; init; } = 12345;
}

/// <summary>Bộ máy chỉnh ảnh theo phong cách. Thuần C#, không phụ thuộc thư viện ngoài.</summary>
public static class PhotoProcessor
{
    public static PixelImage Apply(PixelImage src, Look look, ProcessOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(look);
        options ??= new ProcessOptions();
        double intensity = Math.Clamp(options.Intensity, 0, 1);
        if (intensity <= 0) return src.Clone();

        ImageStats? stats = null;
        if (options.AutoCorrect || look.IsAuto) stats = ImageAnalysis.Analyze(src);
        if (look.IsAuto) look = Looks.Suggest(stats!);

        var p = look.Params;
        var lut = options.AutoCorrect ? AutoCorrection.FromStats(stats!).BuildLuts() : AutoCorrection.Identity.BuildLuts();
        int w = src.Width, h = src.Height;
        var work = new byte[src.Rgba.Length];

        ToneMap(src.Rgba, work, w, h, p, lut);
        if (p.Soften > 0) Soften(work, w, h, p.Soften);
        if (p.Sharpen > 0) Sharpen(work, w, h, p.Sharpen);
        if (p.Vignette > 0 || p.Grain > 0) Finish(work, w, h, p, options.GrainSeed);

        if (intensity < 1) BlendWithSource(src.Rgba, work, intensity);
        return new PixelImage(w, h, work);
    }

    static float Clamp01(float v) => v < 0 ? 0 : (v > 1 ? 1 : v);

    static float Smooth(float e0, float e1, float x)
    {
        float t = Clamp01((x - e0) / (e1 - e0));
        return t * t * (3 - 2 * t);
    }

    static float Curve(float c, float k)
    {
        c = Clamp01(c);
        if (k >= 0)
        {
            float s = c * c * (3 - 2 * c);
            return c + (s - c) * k;
        }
        return 0.5f + (c - 0.5f) * (1 + k * 0.6f);
    }

    static void ToneMap(byte[] src, byte[] dst, int w, int h, LookParams p, float[][] lut)
    {
        float ev = MathF.Pow(2f, (float)p.Exposure);
        float wr = 1f + 0.12f * (float)p.Warmth, wb = 1f - 0.12f * (float)p.Warmth, wg = 1f - 0.06f * (float)p.Tint;
        float shadows = (float)p.Shadows, highlights = (float)p.Highlights, contrast = (float)p.Contrast;
        float fade = (float)p.Fade, sat = (float)p.Saturation, vib = (float)p.Vibrance, split = (float)p.SplitAmount;
        Tone st = p.ShadowTone, ht = p.HighlightTone;
        bool mono = p.Mono;
        float[] lr = lut[0], lg = lut[1], lb = lut[2];

        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                float r = lr[src[i]] * ev * wr;
                float g = lg[src[i + 1]] * ev * wg;
                float b = lb[src[i + 2]] * ev * wb;

                float l = Clamp01(0.299f * r + 0.587f * g + 0.114f * b);
                float d = shadows * 0.30f * (1 - l) * (1 - l) + highlights * 0.30f * l * l;
                r += d; g += d; b += d;

                if (contrast != 0) { r = Curve(r, contrast); g = Curve(g, contrast); b = Curve(b, contrast); }
                else { r = Clamp01(r); g = Clamp01(g); b = Clamp01(b); }

                if (fade > 0)
                {
                    float f = fade * 0.6f, lift = 0.10f * fade;
                    r = r * (1 - f) + lift; g = g * (1 - f) + lift; b = b * (1 - f) + lift;
                }

                float l2 = 0.299f * r + 0.587f * g + 0.114f * b;
                if (mono)
                {
                    r = g = b = l2;
                }
                else if (sat != 0 || vib != 0)
                {
                    float mx = MathF.Max(r, MathF.Max(g, b)), mn = MathF.Min(r, MathF.Min(g, b));
                    float cs = mx > 1e-4f ? (mx - mn) / mx : 0f;
                    float s = MathF.Max(0f, 1f + sat + vib * (1f - cs));
                    r = l2 + (r - l2) * s; g = l2 + (g - l2) * s; b = l2 + (b - l2) * s;
                }

                if (split > 0)
                {
                    float t = Smooth(0.2f, 0.8f, Clamp01(l2));
                    float mr = (float)(st.R + (ht.R - st.R) * t);
                    float mg = (float)(st.G + (ht.G - st.G) * t);
                    float mb = (float)(st.B + (ht.B - st.B) * t);
                    r *= 1 + (mr - 1) * split; g *= 1 + (mg - 1) * split; b *= 1 + (mb - 1) * split;
                }

                dst[i] = (byte)(Clamp01(r) * 255f + 0.5f);
                dst[i + 1] = (byte)(Clamp01(g) * 255f + 0.5f);
                dst[i + 2] = (byte)(Clamp01(b) * 255f + 0.5f);
                dst[i + 3] = src[i + 3];
            }
        });
    }

    /// <summary>Làm mịn giữ cạnh: chỉ pha với bản mờ ở vùng ít chi tiết (da, nền).</summary>
    static void Soften(byte[] px, int w, int h, double amount)
    {
        int r = Math.Max(2, (int)Math.Round(Math.Max(w, h) / 300.0));
        var blur = BoxBlur.Apply(px, w, h, r, 2);
        float amt = (float)amount * 0.9f;
        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                float l0 = 0.299f * px[i] + 0.587f * px[i + 1] + 0.114f * px[i + 2];
                float l1 = 0.299f * blur[i] + 0.587f * blur[i + 1] + 0.114f * blur[i + 2];
                float diff = MathF.Abs(l0 - l1) / 255f;
                float k = amt * (1f - Smooth(0.02f, 0.12f, diff));
                px[i] = (byte)(px[i] + (blur[i] - px[i]) * k + 0.5f);
                px[i + 1] = (byte)(px[i + 1] + (blur[i + 1] - px[i + 1]) * k + 0.5f);
                px[i + 2] = (byte)(px[i + 2] + (blur[i + 2] - px[i + 2]) * k + 0.5f);
            }
        });
    }

    /// <summary>Làm nét bằng unsharp mask, bán kính tự co theo kích thước ảnh.</summary>
    static void Sharpen(byte[] px, int w, int h, double amount)
    {
        int r = Math.Max(1, (int)Math.Round(Math.Max(w, h) / 1800.0));
        var blur = BoxBlur.Apply(px, w, h, r, 2);
        float k = (float)amount * 0.8f;
        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            for (int x = 0; x < w; x++, i += 4)
            {
                for (int c = 0; c < 3; c++)
                {
                    float v = px[i + c] + (px[i + c] - blur[i + c]) * k;
                    px[i + c] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v + 0.5f));
                }
            }
        });
    }

    /// <summary>Tối góc và thêm hạt phim.</summary>
    static void Finish(byte[] px, int w, int h, LookParams p, int seed)
    {
        float vig = (float)p.Vignette, grain = (float)p.Grain;
        float cx = (w - 1) / 2f, cy = (h - 1) / 2f;
        float maxd = MathF.Sqrt(cx * cx + cy * cy);
        if (maxd < 1) maxd = 1;

        Parallel.For(0, h, y =>
        {
            int i = y * w * 4;
            float dy = y - cy;
            for (int x = 0; x < w; x++, i += 4)
            {
                float f = 1f;
                if (vig > 0)
                {
                    float dx = x - cx;
                    float d = MathF.Sqrt(dx * dx + dy * dy) / maxd;
                    float t = Smooth(0.35f, 1.0f, d);
                    f = 1f - vig * 0.7f * t;
                }
                float delta = 0;
                if (grain > 0)
                {
                    float l = (0.299f * px[i] + 0.587f * px[i + 1] + 0.114f * px[i + 2]) / 255f;
                    float amt = grain * 0.10f * (1f - MathF.Abs(2f * l - 1f) * 0.6f);
                    delta = Noise(x, y, seed) * amt * 255f;
                }
                for (int c = 0; c < 3; c++)
                {
                    float v = px[i + c] * f + delta;
                    px[i + c] = (byte)(v < 0 ? 0 : (v > 255 ? 255 : v + 0.5f));
                }
            }
        });
    }

    static float Noise(int x, int y, int seed)
    {
        unchecked
        {
            uint hsh = (uint)(x * 374761393) + (uint)(y * 668265263) + (uint)seed * 2246822519u;
            hsh = (hsh ^ (hsh >> 13)) * 1274126177u;
            hsh ^= hsh >> 16;
            return (hsh & 0xFFFF) / 32767.5f - 1f;
        }
    }

    static void BlendWithSource(byte[] src, byte[] work, double intensity)
    {
        float k = (float)intensity;
        Parallel.For(0, work.Length / 4, px =>
        {
            int i = px * 4;
            for (int c = 0; c < 3; c++)
                work[i + c] = (byte)(src[i + c] + (work[i + c] - src[i + c]) * k + 0.5f);
        });
    }
}

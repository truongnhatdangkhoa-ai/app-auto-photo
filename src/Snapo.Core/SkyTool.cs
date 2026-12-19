namespace Snapo.Core;

public enum SkyMode { None, Enhance, Replace }
public enum SkyPreset { ClearBlue, Sunset, SoftClouds }

/// <summary>Nhận diện bầu trời bằng màu + vùng liên thông từ mép trên ảnh, rồi làm đậm hoặc thay trời.</summary>
public static class SkyTool
{
    /// <summary>Trả về mặt nạ 0..255 kích thước bằng ảnh, hoặc null nếu không thấy bầu trời.</summary>
    public static byte[]? DetectMask(PixelImage img, out double coverage, out double skyExtent)
    {
        coverage = 0; skyExtent = 0;
        var small = img.Downscale(480);
        int sw = small.Width, sh = small.Height;
        byte[] p = small.Rgba;

        var cand = new bool[sw * sh];
        var luma = new float[sw * sh];
        for (int i = 0; i < cand.Length; i++)
        {
            int r = p[i * 4], g = p[i * 4 + 1], b = p[i * 4 + 2];
            int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
            double sat = mx > 0 ? (mx - mn) / (double)mx : 0;
            double l = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            bool blueSky = b >= r && b >= g * 0.92 && sat > 0.12 && l > 0.45;
            bool cloud = l > 0.62 && sat < 0.18 && Math.Abs(r - b) < 24;
            luma[i] = (float)l;
            cand[i] = blueSky || cloud;
        }

        // Vùng liên thông bắt đầu từ 2 hàng trên cùng
        var sky = new bool[sw * sh];
        var stack = new Stack<int>();
        for (int y = 0; y < Math.Min(2, sh); y++)
            for (int x = 0; x < sw; x++)
            {
                int i = y * sw + x;
                if (cand[i] && !sky[i]) { sky[i] = true; stack.Push(i); }
            }
        // Bầu trời trơn mượt: dừng loang khi gặp cạnh sắc (núi, mái nhà, tán cây)
        const float EdgeStop = 0.07f;
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            int x = i % sw, y = i / sw;
            float li = luma[i];
            if (x > 0 && cand[i - 1] && !sky[i - 1] && MathF.Abs(luma[i - 1] - li) < EdgeStop) { sky[i - 1] = true; stack.Push(i - 1); }
            if (x < sw - 1 && cand[i + 1] && !sky[i + 1] && MathF.Abs(luma[i + 1] - li) < EdgeStop) { sky[i + 1] = true; stack.Push(i + 1); }
            if (y > 0 && cand[i - sw] && !sky[i - sw] && MathF.Abs(luma[i - sw] - li) < EdgeStop) { sky[i - sw] = true; stack.Push(i - sw); }
            if (y < sh - 1 && cand[i + sw] && !sky[i + sw] && MathF.Abs(luma[i + sw] - li) < EdgeStop) { sky[i + sw] = true; stack.Push(i + sw); }
        }

        int count = 0;
        var rowCount = new int[sh];
        for (int y = 0; y < sh; y++)
            for (int x = 0; x < sw; x++)
                if (sky[y * sw + x]) { count++; rowCount[y]++; }
        coverage = (double)count / (sw * sh);
        if (coverage < 0.03) return null;

        int lastRow = 0;
        for (int y = 0; y < sh; y++) if (rowCount[y] > sw * 0.01) lastRow = y;
        skyExtent = (lastRow + 1) / (double)sh;

        // Mặt nạ mềm ở độ phân giải thấp rồi phóng to
        var soft = new byte[sw * sh * 4];
        for (int i = 0; i < sky.Length; i++)
        {
            byte v = sky[i] ? (byte)255 : (byte)0;
            soft[i * 4] = soft[i * 4 + 1] = soft[i * 4 + 2] = v; soft[i * 4 + 3] = 255;
        }
        soft = BoxBlur.Apply(soft, sw, sh, Math.Max(2, sw / 120), 2);
        var m = new float[sw * sh];
        for (int i = 0; i < m.Length; i++) m[i] = soft[i * 4] / 255f;

        int w = img.Width, h = img.Height;
        var full = new byte[w * h];
        Parallel.For(0, h, y =>
        {
            float fy = (y + 0.5f) * sh / h - 0.5f;
            for (int x = 0; x < w; x++)
            {
                float v = Dehaze.Bilinear(m, sw, sh, (x + 0.5f) * sw / w - 0.5f, fy);
                full[y * w + x] = (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
            }
        });
        return full;
    }

    public static PixelImage Apply(PixelImage src, SkyMode mode, SkyPreset preset = SkyPreset.ClearBlue, double strength = 1.0)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (mode == SkyMode.None || strength <= 0) return src.Clone();

        var mask = DetectMask(src, out _, out double extent);
        if (mask == null) return src.Clone();
        return mode == SkyMode.Enhance ? Enhance(src, mask, strength) : Replace(src, mask, preset, strength, extent);
    }

    static PixelImage Enhance(PixelImage src, byte[] mask, double strength)
    {
        int w = src.Width, h = src.Height;
        var dst = new byte[src.Rgba.Length];
        byte[] s = src.Rgba;
        float k = (float)strength;
        Parallel.For(0, h, y =>
        {
            float top = 1f - Math.Min(1f, y / (h * 0.6f)); // trên cao đậm hơn
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                float m = mask[y * w + x] / 255f * k;
                float r = s[i] / 255f, g = s[i + 1] / 255f, b = s[i + 2] / 255f;
                if (m > 0)
                {
                    float l = 0.299f * r + 0.587f * g + 0.114f * b;
                    float sat = 1f + 0.45f * m;
                    r = l + (r - l) * sat; g = l + (g - l) * sat; b = l + (b - l) * sat;
                    float dark = 1f - 0.20f * m * (0.4f + 0.6f * top);
                    r *= dark * (1f - 0.06f * m); g *= dark * (1f - 0.02f * m); b *= dark * (1f + 0.04f * m);
                }
                dst[i] = ToByte(r); dst[i + 1] = ToByte(g); dst[i + 2] = ToByte(b); dst[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, dst);
    }

    static PixelImage Replace(PixelImage src, byte[] mask, SkyPreset preset, double strength, double extent)
    {
        var (zenith, horizon, cloudCol, cloudAmt) = preset switch
        {
            SkyPreset.Sunset => (new Tone(0.20, 0.28, 0.55), new Tone(1.00, 0.62, 0.30), new Tone(1.00, 0.75, 0.60), 0.60),
            SkyPreset.SoftClouds => (new Tone(0.42, 0.58, 0.80), new Tone(0.85, 0.88, 0.92), new Tone(0.97, 0.97, 0.98), 0.80),
            _ => (new Tone(0.10, 0.38, 0.80), new Tone(0.62, 0.80, 0.95), new Tone(1.00, 1.00, 1.00), 0.45),
        };

        int w = src.Width, h = src.Height;
        var dst = new byte[src.Rgba.Length];
        byte[] s = src.Rgba;
        float k = (float)strength;
        float ext = (float)Math.Max(extent, 0.1) * h;
        float scale = 3.5f / Math.Max(w, 1);

        Parallel.For(0, h, y =>
        {
            float ty = MathF.Min(1f, y / ext);
            ty = MathF.Pow(ty, 1.2f);
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                float m = mask[y * w + x] / 255f * k;
                float r = s[i] / 255f, g = s[i + 1] / 255f, b = s[i + 2] / 255f;
                if (m > 0)
                {
                    float nr = (float)(zenith.R + (horizon.R - zenith.R) * ty);
                    float ng = (float)(zenith.G + (horizon.G - zenith.G) * ty);
                    float nb = (float)(zenith.B + (horizon.B - zenith.B) * ty);
                    float n = Fbm(x * scale, y * scale * 1.6f);
                    float d = Smooth(0.50f, 0.78f, n) * (float)cloudAmt * 0.85f;
                    nr += ((float)cloudCol.R - nr) * d; ng += ((float)cloudCol.G - ng) * d; nb += ((float)cloudCol.B - nb) * d;
                    r += (nr - r) * m; g += (ng - g) * m; b += (nb - b) * m;
                }
                dst[i] = ToByte(r); dst[i + 1] = ToByte(g); dst[i + 2] = ToByte(b); dst[i + 3] = s[i + 3];
            }
        });
        return new PixelImage(w, h, dst);
    }

    static byte ToByte(float v) => (byte)(v < 0 ? 0 : (v > 1 ? 255 : v * 255f + 0.5f));

    static float Smooth(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    static float Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393) + (uint)(y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    static float ValueNoise(float x, float y)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
        return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
    }

    static float Fbm(float x, float y)
    {
        float sum = 0, amp = 0.5f;
        for (int o = 0; o < 4; o++) { sum += ValueNoise(x, y) * amp; x *= 2.03f; y *= 2.03f; amp *= 0.5f; }
        return sum / 0.9375f;
    }
}

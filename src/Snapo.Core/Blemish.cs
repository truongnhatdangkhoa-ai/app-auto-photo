namespace Snapo.Core;

/// <summary>Tự tìm và xóa mụn, nốt, vết thâm nhỏ trên vùng có màu da (không đụng lông mày, mắt, môi vì không phải vết nhỏ tròn trên da).</summary>
public static class Blemish
{
    public static PixelImage Apply(PixelImage src, double strength)
    {
        ArgumentNullException.ThrowIfNull(src);
        strength = Math.Clamp(strength, 0, 1);
        if (strength <= 0.01) return src;
        var mask = Detect(src, strength);
        return MaskOps.IsEmpty(mask) ? src : Inpaint.Remove(src, mask);
    }

    public static byte[] Detect(PixelImage src, double strength)
    {
        int w = src.Width, h = src.Height, n = w * h;
        int r = Math.Max(3, Math.Min(w, h) / 70);
        var blur = BoxBlur.Apply(src.Rgba, w, h, r, 2);
        // Xét "vùng da" trên bản làm mờ: nốt đỏ / thâm tự nó không còn đúng màu da, nhưng xung quanh nó thì có.
        var skin = SkinSmooth.SkinMask(new PixelImage(w, h, (byte[])blur.Clone()));
        if (MaskOps.IsEmpty(skin)) return new byte[n];
        float darkThr = (float)(9 + (1 - strength) * 14);
        float redThr = (float)(13 + (1 - strength) * 16);
        const float MaxDepth = 60f; // sâu hơn mức này là lỗ mũi, bóng tối... không phải mụn

        var cand = new byte[n];
        var depth = new float[n];
        byte[] p = src.Rgba;
        for (int i = 0; i < n; i++)
        {
            if (skin[i] < 120) continue;
            int j = i * 4;
            float l = 0.299f * p[j] + 0.587f * p[j + 1] + 0.114f * p[j + 2];
            float lb = 0.299f * blur[j] + 0.587f * blur[j + 1] + 0.114f * blur[j + 2];
            float dark = lb - l;
            float red = (p[j] - p[j + 1]) - (blur[j] - blur[j + 1]);
            bool isDark = dark > darkThr && dark < MaxDepth;
            bool isRed = red > redThr && dark > -4f;
            if (isDark || isRed) { cand[i] = 255; depth[i] = Math.Max(dark, red); }
        }

        // Giữ lại các cụm nhỏ, gọn (mụn / nốt); bỏ cụm dài (đường nét) hoặc quá lớn (bóng, mảng da sẫm)
        int maxArea = Math.Clamp((int)(n * 0.0007), 12, 3000);
        var result = new byte[n];
        var seen = new bool[n];
        var stack = new Stack<int>();
        var comp = new List<int>();
        for (int start = 0; start < n; start++)
        {
            if (cand[start] == 0 || seen[start]) continue;
            comp.Clear();
            stack.Push(start); seen[start] = true;
            int minX = w, maxX = 0, minY = h, maxY = 0;
            bool tooBig = false;
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                int cx = c % w, cy = c / w;
                if (!tooBig) comp.Add(c);
                if (comp.Count > maxArea) tooBig = true;
                if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;
                if (cx > 0 && cand[c - 1] != 0 && !seen[c - 1]) { seen[c - 1] = true; stack.Push(c - 1); }
                if (cx < w - 1 && cand[c + 1] != 0 && !seen[c + 1]) { seen[c + 1] = true; stack.Push(c + 1); }
                if (cy > 0 && cand[c - w] != 0 && !seen[c - w]) { seen[c - w] = true; stack.Push(c - w); }
                if (cy < h - 1 && cand[c + w] != 0 && !seen[c + w]) { seen[c + w] = true; stack.Push(c + w); }
            }
            if (tooBig || comp.Count < 3) continue;
            int bw = maxX - minX + 1, bh = maxY - minY + 1;
            if (Math.Max(bw, bh) > 3 * Math.Min(bw, bh) + 2) continue; // quá dài, giống nét vẽ
            foreach (int c in comp) result[c] = 255;
        }
        return result;
    }
}

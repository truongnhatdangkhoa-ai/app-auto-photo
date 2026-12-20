namespace Snapo.Core;

/// <summary>
/// Bù sáng cục bộ cho ảnh ngược sáng: chỉ nâng các vùng tối (theo độ sáng nền đã làm mờ rộng), giữ nguyên màu
/// vì nhân đều ba kênh, và không bao giờ làm tối vùng sáng nên bầu trời không bị xám.
/// </summary>
public static class FillLight
{
    /// <param name="amount">0..1. 1 nâng vùng tối nhất khoảng 1,7 stop.</param>
    public static PixelImage Apply(PixelImage src, double amount)
    {
        ArgumentNullException.ThrowIfNull(src);
        amount = Math.Clamp(amount, 0, 1);
        if (amount < 0.01) return src.Clone();

        int w = src.Width, h = src.Height, n = w * h;
        byte[] s = src.Rgba;

        var grey = new byte[s.Length];
        Parallel.For(0, n, p =>
        {
            int i = p * 4;
            // dùng giá trị lớn hơn của độ sáng và kênh trội nhất để vùng cây cối sẫm màu vẫn được coi là "tối"
            byte l = (byte)(0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2] + 0.5f);
            grey[i] = grey[i + 1] = grey[i + 2] = l; grey[i + 3] = 255;
        });
        // nền rất mờ để không tạo quầng sáng quanh vật thể
        var baseImg = BoxBlur.Apply(grey, w, h, Math.Max(8, Math.Max(w, h) / 24), 3);

        float maxEv = 1.7f * (float)amount;
        var d = new byte[s.Length];
        Parallel.For(0, n, p =>
        {
            int i = p * 4;
            float b = baseImg[i] / 255f;
            // trọng số: 1 ở vùng nền rất tối, về 0 khi nền sáng quá 0,55
            float t = Math.Clamp((b - 0.04f) / 0.51f, 0f, 1f);
            float wgt = 1f - t * t * (3f - 2f * t);
            float gain = MathF.Pow(2f, maxEv * wgt);

            float l = (0.299f * s[i] + 0.587f * s[i + 1] + 0.114f * s[i + 2]) / 255f;
            // điểm ảnh vốn đã sáng (sợi cây hắt sáng, trời lọt qua tán lá) chỉ được nâng ít
            float own = Math.Clamp((l - 0.5f) / 0.4f, 0f, 1f);
            gain = 1f + (gain - 1f) * (1f - own);

            for (int c = 0; c < 3; c++)
            {
                float orig = s[i + c] / 255f;
                float v = orig * gain;
                // đầu gối mềm để không cháy khi nâng; không bao giờ cho kết quả thấp hơn ảnh gốc
                if (v > 0.82f) v = 0.82f + 0.18f * MathF.Tanh((v - 0.82f) / 0.18f);
                if (v < orig) v = orig;
                d[i + c] = (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
            }
            d[i + 3] = s[i + 3];
        });
        return new PixelImage(w, h, d);
    }
}

namespace Snapo.Core;

/// <summary>Làm mờ hộp (box blur) nhanh bằng tổng chạy, giữ nguyên kênh alpha.</summary>
public static class BoxBlur
{
    public static byte[] Apply(byte[] src, int w, int h, int radius, int passes = 2)
    {
        if (radius < 1 || passes < 1) return (byte[])src.Clone();
        var a = (byte[])src.Clone();
        var b = new byte[src.Length];
        for (int k = 0; k < passes; k++)
        {
            Horizontal(a, b, w, h, radius);
            Vertical(b, a, w, h, radius);
        }
        return a;
    }

    static void Horizontal(byte[] s, byte[] d, int w, int h, int r)
    {
        int win = 2 * r + 1;
        Parallel.For(0, h, y =>
        {
            int row = y * w * 4;
            int sr = 0, sg = 0, sb = 0;
            // Cửa sổ cho x = 0: [-r..r] kẹp vào biên
            sr += (r + 1) * s[row]; sg += (r + 1) * s[row + 1]; sb += (r + 1) * s[row + 2];
            for (int k = 1; k <= r; k++)
            {
                int i = row + Math.Min(k, w - 1) * 4;
                sr += s[i]; sg += s[i + 1]; sb += s[i + 2];
            }
            for (int x = 0; x < w; x++)
            {
                if (x > 0)
                {
                    int add = row + Math.Min(x + r, w - 1) * 4;
                    int sub = row + Math.Max(x - r - 1, 0) * 4;
                    sr += s[add] - s[sub]; sg += s[add + 1] - s[sub + 1]; sb += s[add + 2] - s[sub + 2];
                }
                int o = row + x * 4;
                d[o] = (byte)((sr + win / 2) / win);
                d[o + 1] = (byte)((sg + win / 2) / win);
                d[o + 2] = (byte)((sb + win / 2) / win);
                d[o + 3] = s[o + 3];
            }
        });
    }

    static void Vertical(byte[] s, byte[] d, int w, int h, int r)
    {
        int win = 2 * r + 1;
        const int Block = 64;
        int blocks = (w + Block - 1) / Block;
        Parallel.For(0, blocks, bi =>
        {
            int x0 = bi * Block, x1 = Math.Min(w, x0 + Block), bw = x1 - x0;
            var sum = new int[bw * 3];
            for (int x = 0; x < bw; x++)
            {
                int i0 = x0 + x;
                sum[x * 3] += (r + 1) * s[i0 * 4];
                sum[x * 3 + 1] += (r + 1) * s[i0 * 4 + 1];
                sum[x * 3 + 2] += (r + 1) * s[i0 * 4 + 2];
            }
            for (int k = 1; k <= r; k++)
            {
                int rowBase = Math.Min(k, h - 1) * w;
                for (int x = 0; x < bw; x++)
                {
                    int i = (rowBase + x0 + x) * 4;
                    sum[x * 3] += s[i]; sum[x * 3 + 1] += s[i + 1]; sum[x * 3 + 2] += s[i + 2];
                }
            }
            for (int y = 0; y < h; y++)
            {
                if (y > 0)
                {
                    int addRow = Math.Min(y + r, h - 1) * w, subRow = Math.Max(y - r - 1, 0) * w;
                    for (int x = 0; x < bw; x++)
                    {
                        int ia = (addRow + x0 + x) * 4, isb = (subRow + x0 + x) * 4;
                        sum[x * 3] += s[ia] - s[isb];
                        sum[x * 3 + 1] += s[ia + 1] - s[isb + 1];
                        sum[x * 3 + 2] += s[ia + 2] - s[isb + 2];
                    }
                }
                int rowO = y * w;
                for (int x = 0; x < bw; x++)
                {
                    int o = (rowO + x0 + x) * 4;
                    d[o] = (byte)((sum[x * 3] + win / 2) / win);
                    d[o + 1] = (byte)((sum[x * 3 + 1] + win / 2) / win);
                    d[o + 2] = (byte)((sum[x * 3 + 2] + win / 2) / win);
                    d[o + 3] = s[o + 3];
                }
            }
        });
    }
}

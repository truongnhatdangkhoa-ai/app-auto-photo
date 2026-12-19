namespace Snapo.Core;

/// <summary>Tách mặt nạ thành các vùng liền nhau (mỗi người / vật là một vùng) để người dùng bấm chọn.</summary>
public static class Regions
{
    /// <summary>Gán nhãn 1..n cho các vùng liền nhau (4 hướng) của điểm có giá trị &gt; 127; vùng nhỏ hơn minArea bị bỏ (nhãn 0).</summary>
    public static int[] Label(byte[] mask, int w, int h, int minArea, out int count)
    {
        if (mask.Length != w * h) throw new ArgumentException("Mặt nạ không khớp kích thước", nameof(mask));
        var label = new int[w * h];
        var stack = new Stack<int>();
        var members = new List<int>();
        int next = 0;
        for (int start = 0; start < label.Length; start++)
        {
            if (mask[start] <= 127 || label[start] != 0) continue;
            members.Clear();
            stack.Push(start); label[start] = -1;
            while (stack.Count > 0)
            {
                int p = stack.Pop(); members.Add(p);
                int x = p % w, y = p / w;
                if (x > 0) Visit(p - 1);
                if (x < w - 1) Visit(p + 1);
                if (y > 0) Visit(p - w);
                if (y < h - 1) Visit(p + w);
            }
            int id = members.Count >= minArea ? ++next : 0;
            foreach (int m in members) label[m] = id == 0 ? int.MinValue : id;
        }
        for (int i = 0; i < label.Length; i++) if (label[i] == int.MinValue) label[i] = 0;
        count = next;
        return label;

        void Visit(int q)
        {
            if (mask[q] > 127 && label[q] == 0) { label[q] = -1; stack.Push(q); }
        }
    }

    /// <summary>Nhãn tại điểm (x, y); nếu trúng chỗ trống thì tìm vùng gần nhất trong bán kính radius.</summary>
    public static int FindAt(int[] labels, int w, int h, int x, int y, int radius)
    {
        x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1);
        if (labels[y * w + x] != 0) return labels[y * w + x];
        int best = 0; long bestD = long.MaxValue;
        for (int yy = Math.Max(0, y - radius); yy <= Math.Min(h - 1, y + radius); yy++)
            for (int xx = Math.Max(0, x - radius); xx <= Math.Min(w - 1, x + radius); xx++)
            {
                int l = labels[yy * w + xx];
                if (l == 0) continue;
                long d = (long)(xx - x) * (xx - x) + (long)(yy - y) * (yy - y);
                if (d < bestD && d <= (long)radius * radius) { bestD = d; best = l; }
            }
        return best;
    }

    /// <summary>Mặt nạ (255 / 0) gồm các vùng có nhãn nằm trong tập đã chọn.</summary>
    public static byte[] Extract(int[] labels, ISet<int> selected)
    {
        var m = new byte[labels.Length];
        for (int i = 0; i < m.Length; i++) if (labels[i] != 0 && selected.Contains(labels[i])) m[i] = 255;
        return m;
    }
}

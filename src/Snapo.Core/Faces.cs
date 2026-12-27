namespace Snapo.Core;

/// <summary>Một khuôn mặt tìm thấy trong ảnh. Mọi tọa độ theo tỉ lệ 0..1 của ảnh nên dùng được cho cả ảnh xem trước lẫn ảnh gốc.</summary>
/// <param name="Points">5 điểm mốc (x, y): mắt phải, mắt trái, chóp mũi, khóe miệng phải, khóe miệng trái.</param>
public sealed record FaceBox(float X, float Y, float W, float H, float Score, (float X, float Y)[] Points);

/// <summary>Chuẩn bị dữ liệu vào và đọc kết quả của mô hình tìm khuôn mặt YuNet (MIT). Phần chạy ONNX nằm ở Snapo.App.</summary>
public static class FaceDecoder
{
    public const int ModelSize = 640;
    static readonly int[] Strides = { 8, 16, 32 };

    /// <summary>Thu ảnh vào góc trên trái khung 640x640 (phần thừa để đen), xếp kênh B, G, R, giá trị 0..255.</summary>
    public static float[] ToTensor(PixelImage img, out int usedW, out int usedH)
    {
        var s = img.Downscale(ModelSize);
        // ảnh nhỏ được phóng lên để khuôn mặt nhỏ vẫn nhận ra
        if (Math.Max(s.Width, s.Height) < ModelSize)
        {
            double k = ModelSize / (double)Math.Max(s.Width, s.Height);
            s = s.Resized(Math.Clamp((int)Math.Round(s.Width * k), 1, ModelSize), Math.Clamp((int)Math.Round(s.Height * k), 1, ModelSize));
        }
        usedW = s.Width; usedH = s.Height;
        const int N = ModelSize, Plane = N * N;
        var t = new float[3 * Plane];
        for (int y = 0; y < s.Height; y++)
            for (int x = 0; x < s.Width; x++)
            {
                int i = (y * s.Width + x) * 4, o = y * N + x;
                t[o] = s.Rgba[i + 2]; t[Plane + o] = s.Rgba[i + 1]; t[2 * Plane + o] = s.Rgba[i];
            }
        return t;
    }

    /// <param name="output">Lấy một đầu ra của mô hình theo tên (cls_8, obj_8, bbox_8, kps_8, ...).</param>
    public static IReadOnlyList<FaceBox> Decode(Func<string, float[]> output, int usedW, int usedH, float minScore = 0.7f)
    {
        var found = new List<FaceBox>();
        foreach (int st in Strides)
        {
            float[] cls = output("cls_" + st), obj = output("obj_" + st), box = output("bbox_" + st), kps = output("kps_" + st);
            int cols = ModelSize / st;
            for (int i = 0; i < cls.Length; i++)
            {
                float score = MathF.Sqrt(Math.Clamp(cls[i], 0, 1) * Math.Clamp(obj[i], 0, 1));
                if (score < minScore) continue;
                int col = i % cols, row = i / cols;
                float cx = (col + box[i * 4]) * st, cy = (row + box[i * 4 + 1]) * st;
                float w = MathF.Exp(box[i * 4 + 2]) * st, h = MathF.Exp(box[i * 4 + 3]) * st;
                var pts = new (float, float)[5];
                for (int k = 0; k < 5; k++) pts[k] = ((kps[i * 10 + 2 * k] + col) * st / usedW, (kps[i * 10 + 2 * k + 1] + row) * st / usedH);
                found.Add(new FaceBox((cx - w / 2) / usedW, (cy - h / 2) / usedH, w / usedW, h / usedH, score, pts));
            }
        }
        var keep = new List<FaceBox>();
        foreach (var f in found.OrderByDescending(f => f.Score))
            if (keep.All(k => Overlap(k, f) < 0.3f)) keep.Add(f);
        return keep;
    }

    static float Overlap(FaceBox a, FaceBox b)
    {
        float iw = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X), ih = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y);
        if (iw <= 0 || ih <= 0) return 0;
        float inter = iw * ih;
        return inter / (a.W * a.H + b.W * b.H - inter);
    }
}

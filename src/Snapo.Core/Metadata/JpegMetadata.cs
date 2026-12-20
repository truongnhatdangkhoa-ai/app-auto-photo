namespace Snapo.Core;

/// <summary>
/// Sao chép thông tin EXIF (ngày chụp, máy ảnh, GPS...) từ ảnh JPEG gốc sang ảnh xuất ra.
/// Chỉ thao tác trên byte của file nên không cần thư viện ảnh. Hướng ảnh (Orientation) được đặt về 1 vì app đã xoay ảnh đúng chiều.
/// </summary>
public static class JpegMetadata
{
    static ReadOnlySpan<byte> ExifId => new byte[] { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 };

    public static bool IsJpeg(byte[] data) => data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8;

    /// <summary>Lấy nguyên đoạn APP1 Exif (gồm cả 0xFFE1 và độ dài) từ file JPEG; không có thì trả null.</summary>
    public static byte[]? ExtractExif(byte[] jpeg)
    {
        if (!IsJpeg(jpeg)) return null;
        int p = 2;
        while (p + 4 <= jpeg.Length && jpeg[p] == 0xFF)
        {
            byte marker = jpeg[p + 1];
            if (marker == 0xDA || marker == 0xD9) break;                   // bắt đầu dữ liệu ảnh
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { p += 2; continue; }
            int len = (jpeg[p + 2] << 8) | jpeg[p + 3];
            if (len < 2 || p + 2 + len > jpeg.Length) return null;
            if (marker == 0xE1 && len >= 8 && jpeg.AsSpan(p + 4, 6).SequenceEqual(ExifId))
                return jpeg.AsSpan(p, 2 + len).ToArray();
            p += 2 + len;
        }
        return null;
    }

    /// <summary>Đặt thẻ Orientation (0x0112) về 1 trong bản sao của đoạn APP1. Trả về bản sao đã sửa.</summary>
    public static byte[] ResetOrientation(byte[] app1)
    {
        var copy = (byte[])app1.Clone();
        int t = 10;                                                        // 2 (marker) + 2 (độ dài) + 6 ("Exif\0\0")
        if (copy.Length < t + 8) return copy;
        bool le = copy[t] == 'I' && copy[t + 1] == 'I';
        if (!le && !(copy[t] == 'M' && copy[t + 1] == 'M')) return copy;
        int U16(int o) => le ? copy[o] | (copy[o + 1] << 8) : (copy[o] << 8) | copy[o + 1];
        long U32(int o) => le ? (uint)(copy[o] | (copy[o + 1] << 8) | (copy[o + 2] << 16) | (copy[o + 3] << 24))
                              : (uint)((copy[o] << 24) | (copy[o + 1] << 16) | (copy[o + 2] << 8) | copy[o + 3]);
        long ifd = U32(t + 4);
        if (ifd < 8 || t + ifd + 2 > copy.Length) return copy;
        int pos = (int)(t + ifd);
        int count = U16(pos);
        pos += 2;
        for (int i = 0; i < count && pos + 12 <= copy.Length; i++, pos += 12)
        {
            if (U16(pos) != 0x0112) continue;
            if (U16(pos + 2) != 3) break;                                  // kiểu SHORT
            if (le) { copy[pos + 8] = 1; copy[pos + 9] = 0; } else { copy[pos + 8] = 0; copy[pos + 9] = 1; }
            break;
        }
        return copy;
    }

    /// <summary>Chèn đoạn APP1 Exif vào JPEG (đặt ngay sau SOI / JFIF), bỏ APP1 Exif có sẵn nếu có.</summary>
    public static byte[] InjectExif(byte[] jpeg, byte[] app1)
    {
        if (!IsJpeg(jpeg) || app1.Length < 12) return jpeg;
        var existing = ExtractExif(jpeg);
        var body = jpeg;
        if (existing != null)
        {
            int at = jpeg.AsSpan().IndexOf(existing);
            if (at > 0)
            {
                body = new byte[jpeg.Length - existing.Length];
                Buffer.BlockCopy(jpeg, 0, body, 0, at);
                Buffer.BlockCopy(jpeg, at + existing.Length, body, at, jpeg.Length - at - existing.Length);
            }
        }
        int insertAt = 2;
        if (body.Length > 6 && body[2] == 0xFF && body[3] == 0xE0)         // giữ JFIF (APP0) đứng trước
            insertAt = 4 + ((body[4] << 8) | body[5]);
        if (insertAt > body.Length) return jpeg;
        var result = new byte[body.Length + app1.Length];
        Buffer.BlockCopy(body, 0, result, 0, insertAt);
        Buffer.BlockCopy(app1, 0, result, insertAt, app1.Length);
        Buffer.BlockCopy(body, insertAt, result, insertAt + app1.Length, body.Length - insertAt);
        return result;
    }

    /// <summary>Sao EXIF từ ảnh gốc sang ảnh JPEG đã xuất (nếu gốc có), đặt hướng ảnh về 1.</summary>
    public static byte[] CopyExif(byte[] originalFile, byte[] exportedJpeg)
    {
        var exif = ExtractExif(originalFile);
        return exif == null ? exportedJpeg : InjectExif(exportedJpeg, ResetOrientation(exif));
    }
}

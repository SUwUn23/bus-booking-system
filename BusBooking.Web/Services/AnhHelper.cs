namespace BusBooking.Web.Services;

/// <summary>
/// Kiểm tra ảnh tải lên bằng "magic bytes" ở đầu tệp.
///
/// <para>
/// Chỉ kiểm tra phần mở rộng tên file là không đủ: đổi tên <c>doc.html</c>
/// thành <c>anh.png</c> là qua được bước kiểm tra đuôi. Hàm này đọc vài byte
/// đầu và chỉ chấp nhận JPG / PNG / WebP thật.
/// </para>
/// </summary>
public static class AnhHelper
{
    /// <summary>Dung lượng tối đa cho một ảnh tải lên (2MB).</summary>
    public const long KichThuocToiDa = 2 * 1024 * 1024;

    /// <summary>
    /// Nhận diện ảnh. Trả về đuôi file tương ứng (<c>jpg</c>/<c>png</c>/<c>webp</c>)
    /// hoặc <c>null</c> nếu không phải ảnh được hỗ trợ.
    /// </summary>
    public static string? NhanDien(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF)
            return "jpg";

        if (d.Length >= 8 &&
            d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47 &&
            d[4] == 0x0D && d[5] == 0x0A && d[6] == 0x1A && d[7] == 0x0A)
            return "png";

        if (d.Length >= 12 &&
            d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' &&
            d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P')
            return "webp";

        return null;
    }

    /// <summary>
    /// Đọc toàn bộ tệp vào bộ nhớ (đã giới hạn 2MB ở nơi gọi) và nhận diện.
    /// </summary>
    public static async Task<(byte[] NoiDung, string DinhDang)?> DocVaNhanDienAsync(
        Stream nguon, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await nguon.CopyToAsync(ms, ct);

        var noiDung = ms.ToArray();
        var dinhDang = NhanDien(noiDung);

        return dinhDang is null ? null : (noiDung, dinhDang);
    }

    /// <summary>
    /// Chuyển một chuỗi thành "slug" an toàn để dùng trong tên tệp:
    /// chỉ giữ chữ, số và dấu gạch ngang.
    /// </summary>
    public static string Slug(string? raw, string macDinh = "anh")
    {
        if (string.IsNullOrWhiteSpace(raw)) return macDinh;

        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (var ch in raw.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch) && ch < 128) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }

        var s = sb.ToString().Trim('-');
        return s.Length == 0 ? macDinh : (s.Length > 40 ? s[..40] : s);
    }
}

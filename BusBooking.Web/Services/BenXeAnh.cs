namespace BusBooking.Web.Services;

/// <summary>
/// Ảnh + màu chủ đạo cho từng bến xe.
/// - Ảnh GỐC đặt tại assets-src/images/benxe/{maCode chữ thường}.jpg (1000×667)
///   — ngoài wwwroot nên không deploy, chỉ dùng làm nguồn sinh biến thể WebP.
/// - Bản phục vụ: wwwroot/images/benxe/{maCode}-400.webp (1x) và -800.webp (2x).
/// - Màu lấy theo tông trội của chính bức ảnh, đã hạ độ sáng để chữ trắng
///   nằm trên nền ảnh vẫn đạt tương phản đọc được.
/// - Bến chưa có ảnh sẽ dùng nền gradient theo màu, không bao giờ để trống.
/// </summary>
public static class BenXeAnh
{
    private static readonly Dictionary<string, string> MauTheoBen =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SGN"] = "#2E5F8A",   // xanh dầu Miền Đông
            ["HAN"] = "#8A3B3B",   // đỏ gạch Mỹ Đình
            ["DLT"] = "#3F6B52",   // xanh thông Đà Lạt
            ["NTR"] = "#1F7A75",   // xanh ngọc Nha Trang
            ["DAD"] = "#B07A2A",   // vàng cát Đà Nẵng
            ["HPH"] = "#2C6E8F",   // xanh biển Hải Phòng
            ["VTU"] = "#9C6B2F",   // vàng nắng Vũng Tàu
            ["CTH"] = "#8A4A38",   // đất phù sa Cần Thơ
            ["SPA"] = "#4A6350",   // xanh rừng Sa Pa
            ["BMT"] = "#7B4A2E",   // đất bazan Buôn Ma Thuột
            ["HUE"] = "#7A5C8A",   // tím cố đô Huế
        };

    private const string MauMacDinh = "#33506B";

    /// <summary>
    /// Màu chủ đạo của bến. Bến chưa có ảnh sẽ nhận màu sinh từ mã bến
    /// (cùng mã -> cùng màu), để thẻ không bao giờ thành một ô tối trơn.
    /// </summary>
    public static string Mau(string? maCode)
    {
        if (string.IsNullOrWhiteSpace(maCode)) return MauMacDinh;
        var code = maCode.Trim().ToUpperInvariant();
        if (MauTheoBen.TryGetValue(code, out var mau)) return mau;

        // Bùa màu ổn định theo mã: 8 sắc độ xanh lam rải đều + độ sáng cố định
        var hash = 0;
        foreach (var ch in code) hash = hash * 31 + ch;
        var hue = Math.Abs(hash) % 360;
        var (r, g, b) = HsvToRgb(hue, 0.38, 0.42);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static (int R, int G, int B) HsvToRgb(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x)
        };
        return ((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    /// <summary>
    /// Đường dẫn ảnh bến; chuỗi rỗng nếu bến chưa có ảnh.
    /// Trả bản WebP 800px (~55% nhẹ hơn JPEG gốc 1000px) — tile chỉ hiển thị
    /// rộng ~270px nên 800px là đủ cho cả màn hình 2x.
    /// </summary>
    public static string Anh(string? maCode)
    {
        if (string.IsNullOrWhiteSpace(maCode)) return string.Empty;
        var code = maCode.Trim().ToLowerInvariant();
        return MauTheoBen.ContainsKey(code.ToUpperInvariant())
            ? $"/images/benxe/{code}-800.webp"
            : string.Empty;
    }

    /// <summary>
    /// Bản 400px cho màn 1x — xem ghi chú ở <see cref="TuyenAnh.AnhNho"/>.
    /// </summary>
    public static string AnhNho(string? maCode)
    {
        if (string.IsNullOrWhiteSpace(maCode)) return string.Empty;
        var code = maCode.Trim().ToLowerInvariant();
        return MauTheoBen.ContainsKey(code.ToUpperInvariant())
            ? $"/images/benxe/{code}-400.webp"
            : string.Empty;
    }
}

namespace BusBooking.Web.Services;

/// <summary>
/// Ảnh bìa + màu chủ đạo cho từng tuyến.
/// - Ảnh GỐC đặt tại assets-src/images/tuyen/{maCode chữ thường}.jpg (1000×625)
///   — nằm ngoài wwwroot nên không bị deploy, chỉ dùng làm nguồn để sinh lại
///   các biến thể WebP.
/// - Bản phục vụ: wwwroot/images/tuyen/{maCode}-400.webp (màn 1x) và
///   {maCode}-800.webp (màn 2x).
/// - Màu lấy theo tông trội của chính bức ảnh (đã hạ độ sáng để chữ trắng đạt
///   tương phản ≥ 4.5:1), nhờ vậy dải màu và ảnh trông liền mạch.
/// - Tuyến là CÓ HƯỚNG: "DLT-SGN" là mã khác "SGN-DLT" nhưng dùng chung một ảnh,
///   nên <see cref="ChuanHoa"/> tự quy về mã đã có ảnh để chiều về không bị trắng.
/// </summary>
public static class TuyenAnh
{
    private static readonly Dictionary<string, string> MauTheoTuyen =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SGN-DLT"] = "#4A6350",   // xanh thông Đà Lạt
            ["SGN-NTR"] = "#1F7A75",   // xanh ngọc vịnh Nha Trang
            ["SGN-VTU"] = "#9C6B2F",   // vàng nắng Vũng Tàu
            ["DLT-NTR"] = "#4F6B2E",   // xanh đèo núi
            ["SGN-CTH"] = "#8A4A38",   // đất phù sa Cần Thơ
            ["HAN-SPA"] = "#456B3C",   // ruộng bậc thang Sa Pa
            ["SGN-BMT"] = "#7B4A2E",   // đất bazan Buôn Ma Thuột
            ["HAN-HPH"] = "#1D5A78",   // biển Hải Phòng
        };

    private const string MauMacDinh = "#33506B";

    /// <summary>
    /// Quy mã tuyến về mã đã có ảnh: ưu tiên chính nó, sau đó tới chiều đảo.
    /// Trả null nếu tuyến chưa có ảnh (UI sẽ dùng nền gradient theo màu).
    /// </summary>
    private static string? ChuanHoa(string? maCode)
    {
        if (string.IsNullOrWhiteSpace(maCode)) return null;

        var code = maCode.Trim().ToUpperInvariant();
        if (MauTheoTuyen.ContainsKey(code)) return code;

        // Chiều về "DLT-SGN" -> thử "SGN-DLT"
        var i = code.IndexOf('-');
        if (i > 0 && i < code.Length - 1)
        {
            var nguoc = string.Concat(code.AsSpan(i + 1), "-", code.AsSpan(0, i));
            if (MauTheoTuyen.ContainsKey(nguoc)) return nguoc;
        }

        return null;
    }

    public static string Mau(string? maCode)
    {
        var code = ChuanHoa(maCode);
        return code is not null && MauTheoTuyen.TryGetValue(code, out var mau)
            ? mau
            : MauMacDinh;
    }

    /// <summary>
    /// Đường dẫn ảnh bìa; chuỗi rỗng nếu tuyến chưa có ảnh.
    /// WebP 800px thay cho JPEG 1000px: tile chỉ rộng ~270px, nên bản 800px
    /// vẫn nét ở màn 2x mà nhẹ hơn khoảng một nửa.
    /// </summary>
    public static string Anh(string? maCode)
    {
        var code = ChuanHoa(maCode);
        return code is null ? string.Empty : $"/images/tuyen/{code.ToLowerInvariant()}-800.webp";
    }

    /// <summary>
    /// Bản 400px cho màn 1x. Tile chỉ rộng ~268px nên bản 800px là thừa gấp ba
    /// lần trên màn 1x (vd 82KB thay vì 21KB) — dùng kèm <c>image-set()</c> để
    /// trình duyệt tự chọn theo DPR.
    /// </summary>
    public static string AnhNho(string? maCode)
    {
        var code = ChuanHoa(maCode);
        return code is null ? string.Empty : $"/images/tuyen/{code.ToLowerInvariant()}-400.webp";
    }
}

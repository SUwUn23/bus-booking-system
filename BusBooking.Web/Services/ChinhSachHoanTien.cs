namespace BusBooking.Web.Services;

/// <summary>Một mốc trong bảng chính sách hoàn tiền (dùng để hiển thị cho khách).</summary>
public sealed record MocHoanTien(string ThoiGian, string MucHoan, int PhanTram);

/// <summary>Kết quả tính hoàn tiền cho một đơn cụ thể.</summary>
public sealed record KetQuaHoanTien(
    bool ConHuyDuoc,
    decimal SoTienGoc,
    decimal SoTienHoan,
    int PhanTram,
    string MoTa)
{
    public decimal SoTienGiuLai => Math.Max(0, SoTienGoc - SoTienHoan);
    public bool CoHoanTien => SoTienHoan > 0;
}

/// <summary>
/// Chính sách hủy đơn &amp; hoàn tiền, tính theo khoảng cách từ lúc hủy
/// tới giờ khởi hành. Càng sát giờ thì tỉ lệ hoàn càng thấp vì ghế khó bán lại.
///
///   Còn ≥ 24 giờ      → hoàn 100%
///   Còn 6 – 24 giờ    → hoàn 70%
///   Còn 2 – 6 giờ     → hoàn 50%
///   Còn &lt; 2 giờ       → không hoàn
///   Đã khởi hành      → không hủy được
/// </summary>
public static class ChinhSachHoanTien
{
    /// <summary>Bảng mốc hiển thị ở trang xác nhận hủy.</summary>
    public static readonly IReadOnlyList<MocHoanTien> BangMoc = new[]
    {
        new MocHoanTien("Trước giờ khởi hành từ 24 giờ", "100%", 100),
        new MocHoanTien("Từ 6 đến dưới 24 giờ", "70%", 70),
        new MocHoanTien("Từ 2 đến dưới 6 giờ", "50%", 50),
        new MocHoanTien("Dưới 2 giờ", "Không hoàn", 0)
    };

    public static KetQuaHoanTien Tinh(DateTime gioKhoiHanh, decimal tongTien, DateTime now)
    {
        var conLai = gioKhoiHanh - now;

        if (conLai <= TimeSpan.Zero)
        {
            return new KetQuaHoanTien(false, tongTien, 0, 0,
                "Chuyến đã khởi hành nên không thể hủy đơn.");
        }

        var (phanTram, moTa) = conLai switch
        {
            var t when t >= TimeSpan.FromHours(24) => (100, "Hủy trước 24 giờ — hoàn toàn bộ tiền vé."),
            var t when t >= TimeSpan.FromHours(6) => (70, "Hủy trước 6–24 giờ — hoàn 70% tiền vé."),
            var t when t >= TimeSpan.FromHours(2) => (50, "Hủy trước 2–6 giờ — hoàn 50% tiền vé."),
            _ => (0, "Hủy sát giờ khởi hành (dưới 2 giờ) — không hoàn tiền.")
        };

        // Làm tròn xuống tới 1.000đ để số tiền hoàn luôn là số đẹp, không lẻ đồng
        var soTien = Math.Floor(tongTien * phanTram / 100m / 1000m) * 1000m;

        return new KetQuaHoanTien(true, tongTien, soTien, phanTram, moTa);
    }
}

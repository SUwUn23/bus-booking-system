namespace BusBooking.Web.Models;

/// <summary>
/// Trạng thái đơn đặt chỗ. Dùng hằng số thay vì số trần rải khắp code —
/// trước đây mỗi chỗ tự viết <c>TrangThai == 1</c> nên rất dễ hiểu sai.
/// </summary>
public static class TrangThaiDon
{
    /// <summary>Chờ thanh toán online — ghế đang giữ, tự hủy sau 10 phút.</summary>
    public const byte ChoThanhToan = 0;

    /// <summary>Đã thu tiền (online hoặc tiền mặt tại xe).</summary>
    public const byte DaThanhToan = 1;

    /// <summary>Khách hoặc quản trị hủy.</summary>
    public const byte DaHuy = 2;

    /// <summary>Hết hạn giữ chỗ, ghế đã được nhả.</summary>
    public const byte HetHan = 3;

    /// <summary>
    /// Đã đặt và giữ ghế chắc chắn, khách trả tiền mặt cho nhân viên khi lên xe.
    /// Ghế ở trạng thái "đã bán", vé hợp lệ, nhưng CHƯA ghi nhận doanh thu.
    /// </summary>
    public const byte ChoThuTaiXe = 4;

    /// <summary>Quá giờ khởi hành mà chưa thu được tiền — khách không đến.</summary>
    public const byte KhongDen = 5;

    /// <summary>Đơn đã kết thúc, không còn hiệu lực.</summary>
    public static bool DaKetThuc(byte trangThai)
        => trangThai is DaHuy or HetHan or KhongDen;

    /// <summary>Nhãn hiển thị cho khách và quản trị.</summary>
    public static string Nhan(byte trangThai) => trangThai switch
    {
        ChoThanhToan => "Chờ thanh toán",
        DaThanhToan => "Đã thanh toán",
        DaHuy => "Đã hủy",
        HetHan => "Hết hạn giữ chỗ",
        ChoThuTaiXe => "Thu tiền khi lên xe",
        KhongDen => "Không đến",
        _ => "Không xác định"
    };

    /// <summary>Tên lớp CSS badge tương ứng (dùng các lớp đã có trong site.css).</summary>
    public static string Badge(byte trangThai) => trangThai switch
    {
        ChoThanhToan => "badge-warn",
        DaThanhToan => "badge-ok",
        ChoThuTaiXe => "badge-brand",
        DaHuy or HetHan or KhongDen => "badge-danger",
        _ => "badge-navy"
    };
}

/// <summary>Phương thức thanh toán của đơn.</summary>
public static class PhuongThucThanhToan
{
    public const byte Online = 1;
    public const byte TaiXe = 2;

    public static string Nhan(byte phuongThuc)
        => phuongThuc == TaiXe ? "Tiền mặt tại xe" : "Trực tuyến";
}

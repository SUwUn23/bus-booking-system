using BusBooking.Web.Models;

namespace BusBooking.Web.Services;

/// <summary>
/// Quy tắc chuyển hướng sau khi đăng nhập: mỗi vai trò có khu mặc định riêng,
/// và <c>ReturnUrl</c> chỉ được tôn trọng khi trỏ tới khu mà vai trò đó có quyền.
///
/// <para>
/// Tách khỏi controller để test được: đây là chỗ dễ sinh lỗi open-redirect
/// (chuyển người dùng sang trang ngoài) hoặc đẩy khách hàng vào /admin rồi
/// nhận màn 403 khó hiểu.
/// </para>
/// </summary>
public static class ChuyenHuongHelper
{
    /// <summary>Trang mặc định của từng vai trò sau khi đăng nhập xong.</summary>
    public static string MacDinhTheoVaiTro(string vaiTro) => vaiTro switch
    {
        VaiTro.QuanTri => "/admin",
        VaiTro.SoatVe => "/soat-ve",
        _ => "/"
    };

    /// <summary>
    /// Đích khi bấm vào tên tài khoản ở header.
    ///
    /// <para>
    /// Trước đây header luôn trỏ <c>/tai-khoan</c> (trang hồ sơ khách). Admin bấm
    /// vào bị <c>HoSoController</c> đá về <c>/dang-nhap?ReturnUrl=/tai-khoan</c>,
    /// rồi trang đăng nhập lại đẩy ngược về <c>/tai-khoan</c> — vòng lặp chuyển
    /// hướng vô hạn. Mỗi vai trò phải về đúng khu của mình.
    /// </para>
    /// </summary>
    public static string KhuTaiKhoanTheoVaiTro(string vaiTro) => vaiTro switch
    {
        VaiTro.QuanTri => "/admin",
        VaiTro.SoatVe => "/soat-ve",
        _ => "/tai-khoan"
    };

    /// <summary>Tooltip của liên kết tên tài khoản, khớp với <see cref="KhuTaiKhoanTheoVaiTro"/>.</summary>
    public static string TieuDeTaiKhoanTheoVaiTro(string vaiTro) => vaiTro switch
    {
        VaiTro.QuanTri => "Về bảng điều khiển quản trị",
        VaiTro.SoatVe => "Về bảng điều khiển soát vé",
        _ => "Thông tin tài khoản"
    };

    /// <summary>
    /// <paramref name="vaiTro"/> có được phép vào <paramref name="duongDan"/> không.
    ///
    /// <para>
    /// Quản trị vào được mọi nơi. Nhân viên soát vé chỉ vào khu /soat-ve. Khách
    /// hàng vào mọi nơi trừ hai khu nội bộ. Đường dẫn phải là đường dẫn nội bộ
    /// tuyệt đối: bắt đầu bằng một dấu "/" và không phải "//" (giao thức-relative
    /// sẽ trỏ sang host khác).
    /// </para>
    /// </summary>
    public static bool DuocPhepToi(string vaiTro, string? duongDan)
    {
        if (string.IsNullOrWhiteSpace(duongDan)) return false;
        if (!duongDan.StartsWith('/')) return false;
        if (duongDan.StartsWith("//", StringComparison.Ordinal)) return false;

        /* "/\evil.com": một số trình duyệt hiểu dấu "\" như "/" nên chuỗi này
           thoát ra host khác. Chặn ngay tại đây dù Url.IsLocalUrl cũng đã chặn. */
        if (duongDan.StartsWith("/\\", StringComparison.Ordinal)) return false;

        if (vaiTro == VaiTro.QuanTri) return true;

        var laQuanTri = LaKhu(duongDan, "/admin");
        var laSoatVe = LaKhu(duongDan, "/soat-ve");

        return vaiTro == VaiTro.SoatVe
            ? laSoatVe
            : !laQuanTri && !laSoatVe;
    }

    /// <summary>
    /// So khớp theo Ranh giới đường dẫn: "/admin" và "/admin/..." khớp,
    /// nhưng "/administrator" thì không.
    /// </summary>
    private static bool LaKhu(string duongDan, string khu)
        => duongDan.Equals(khu, StringComparison.OrdinalIgnoreCase)
           || duongDan.StartsWith(khu + "/", StringComparison.OrdinalIgnoreCase);
}

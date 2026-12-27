namespace BusBooking.Web.Models;

/// <summary>
/// Tên role dùng trong <c>[Authorize(Roles = ...)]</c> và trong claim.
/// Gom về một chỗ để không còn chuỗi "Admin"/"SoatVe" viết tay rải rác —
/// gõ sai một chữ là mất quyền hoặc mở quyền nhầm.
/// </summary>
public static class VaiTro
{
    /// <summary>Quản trị đầy đủ — tài khoản cấu hình trong appsettings.</summary>
    public const string QuanTri = "Admin";

    /// <summary>Nhân viên soát vé — chỉ soát vé và thu tiền mặt tại xe.</summary>
    public const string SoatVe = "SoatVe";

    /// <summary>Khách hàng đã đăng nhập.</summary>
    public const string KhachHang = "KhachHang";

    /// <summary>Chuỗi dùng cho [Authorize(Roles = ...)] của khu soát vé.</summary>
    public const string SoatVeHoacQuanTri = SoatVe + "," + QuanTri;
}

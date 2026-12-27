using System.Security.Claims;
using BusBooking.Web.Models;
using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Phân quyền giữa khách hàng / nhân viên soát vé / quản trị.
///
/// <para>
/// Bài test quan trọng nhất ở đây là <see cref="MaKhachHang_NhanVienSoatVe_KhongDuocCoiLaKhach"/>:
/// trước khi tách role, hàm này chỉ kiểm tra NameIdentifier &gt; 0 nên nhân viên
/// số 1 sẽ được coi là khách hàng số 1 và xem được đơn của người khác.
/// </para>
/// </summary>
public class PhanQuyenTests
{
    private static ClaimsPrincipal Dung(string vaiTro, string nameIdentifier)
        => new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, nameIdentifier),
            new Claim(ClaimTypes.Name, "Người dùng thử"),
            new Claim(ClaimTypes.Role, vaiTro)
        }, "TestScheme"));

    [Fact]
    public void MaKhachHang_NhanVienSoatVe_KhongDuocCoiLaKhach()
    {
        // NameIdentifier = 1 trùng với MaKhachHang = 1 -> phải bị chặn bằng role
        var nv = Dung(VaiTro.SoatVe, "1");

        Assert.Null(nv.MaKhachHang());
    }

    [Fact]
    public void MaKhachHang_QuanTri_KhongDuocCoiLaKhach()
        => Assert.Null(Dung(VaiTro.QuanTri, "1").MaKhachHang());

    [Fact]
    public void MaKhachHang_KhachHangDangNhap_TraVeDungId()
        => Assert.Equal(42, Dung(VaiTro.KhachHang, "42").MaKhachHang());

    [Fact]
    public void MaKhachHang_ChuaDangNhap_TraVeNull()
        => Assert.Null(new ClaimsPrincipal(new ClaimsIdentity()).MaKhachHang());

    [Fact]
    public void CoTheSoatVe_DungVoiHaiRole()
    {
        Assert.True(Dung(VaiTro.SoatVe, "1").CoTheSoatVe());
        Assert.True(Dung(VaiTro.QuanTri, "0").CoTheSoatVe());
    }

    [Fact]
    public void CoTheSoatVe_SaiVoiKhachHang()
        => Assert.False(Dung(VaiTro.KhachHang, "7").CoTheSoatVe());

    [Fact]
    public void ChuoiAuthorize_ChuaCaHaiRole()
    {
        var phan = VaiTro.SoatVeHoacQuanTri.Split(',');

        Assert.Contains(VaiTro.SoatVe, phan);
        Assert.Contains(VaiTro.QuanTri, phan);
        Assert.Equal(2, phan.Length);
    }

    [Fact]
    public void TenRole_KhongTrungNhau()
    {
        Assert.NotEqual(VaiTro.QuanTri, VaiTro.SoatVe);
        Assert.NotEqual(VaiTro.SoatVe, VaiTro.KhachHang);
        Assert.NotEqual(VaiTro.QuanTri, VaiTro.KhachHang);
    }
}

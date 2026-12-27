using BusBooking.Web.Models;
using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Sau khi gộp ba trang đăng nhập làm một, chỗ dễ sai nhất là chuyển hướng:
/// đẩy khách hàng vào /admin (rồi ăn 403), hoặc tôn trọng ReturnUrl trỏ ra
/// trang ngoài (open-redirect). Bộ test này khóa cả hai hành vi.
/// </summary>
public class ChuyenHuongTests
{
    [Theory]
    [InlineData(VaiTro.QuanTri, "/admin")]
    [InlineData(VaiTro.SoatVe, "/soat-ve")]
    [InlineData(VaiTro.KhachHang, "/")]
    public void MacDinhTheoVaiTro_TraVeDungKhu(string vaiTro, string mongDoi)
        => Assert.Equal(mongDoi, ChuyenHuongHelper.MacDinhTheoVaiTro(vaiTro));

    /* Hồi quy: admin bấm tên tài khoản ở header từng bị đẩy sang /tai-khoan,
       rồi /dang-nhap đẩy ngược lại /tai-khoan -> vòng lặp chuyển hướng.
       Liên kết phải trỏ đúng khu của từng vai trò. */
    [Theory]
    [InlineData(VaiTro.QuanTri, "/admin")]
    [InlineData(VaiTro.SoatVe, "/soat-ve")]
    [InlineData(VaiTro.KhachHang, "/tai-khoan")]
    public void KhuTaiKhoanTheoVaiTro_TraVeDungKhu(string vaiTro, string mongDoi)
        => Assert.Equal(mongDoi, ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(vaiTro));

    [Fact]
    public void KhuTaiKhoan_KhongBaoGioTroVeTrangHoSoKhachVoiAdmin()
    {
        // Chốt cứng: admin không được trỏ /tai-khoan (nguyên nhân vòng lặp cũ).
        Assert.NotEqual("/tai-khoan", ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(VaiTro.QuanTri));
        Assert.NotEqual("/tai-khoan", ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(VaiTro.SoatVe));
    }

    [Theory]
    [InlineData(VaiTro.QuanTri, "Về bảng điều khiển quản trị")]
    [InlineData(VaiTro.SoatVe, "Về bảng điều khiển soát vé")]
    [InlineData(VaiTro.KhachHang, "Thông tin tài khoản")]
    public void TieuDeTaiKhoanTheoVaiTro_KhopVoiDichDen(string vaiTro, string mongDoi)
        => Assert.Equal(mongDoi, ChuyenHuongHelper.TieuDeTaiKhoanTheoVaiTro(vaiTro));

    [Fact]
    public void KhuTaiKhoan_MoiVaiTroCoDichDenKhacNhau()
    {
        var dichDen = new[]
        {
            ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(VaiTro.QuanTri),
            ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(VaiTro.SoatVe),
            ChuyenHuongHelper.KhuTaiKhoanTheoVaiTro(VaiTro.KhachHang)
        };

        Assert.Equal(dichDen.Length, dichDen.Distinct().Count());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/admin")]
    [InlineData("/admin/don-hang")]
    [InlineData("/soat-ve")]
    [InlineData("/soat-ve/xac-thuc")]
    [InlineData("/dat-ve/tra-cuu")]
    public void QuanTri_VaoDuocMoiNoi(string duongDan)
        => Assert.True(ChuyenHuongHelper.DuocPhepToi(VaiTro.QuanTri, duongDan));

    [Theory]
    [InlineData("/soat-ve", true)]
    [InlineData("/soat-ve/", true)]
    [InlineData("/soat-ve/xac-thuc", true)]
    [InlineData("/admin", false)]
    [InlineData("/admin/don-hang", false)]
    [InlineData("/", false)]
    [InlineData("/dat-ve/tra-cuu", false)]
    public void SoatVe_ChiVaoKhuSoatVe(string duongDan, bool mongDoi)
        => Assert.Equal(mongDoi, ChuyenHuongHelper.DuocPhepToi(VaiTro.SoatVe, duongDan));

    [Theory]
    [InlineData("/", true)]
    [InlineData("/chuyen-xe", true)]
    [InlineData("/dat-ve/tra-cuu", true)]
    [InlineData("/ho-so", true)]
    [InlineData("/admin", false)]
    [InlineData("/admin/don-hang", false)]
    [InlineData("/soat-ve", false)]
    [InlineData("/soat-ve/mo-qr", false)]
    public void KhachHang_KhongVaoKhuNoiBo(string duongDan, bool mongDoi)
        => Assert.Equal(mongDoi, ChuyenHuongHelper.DuocPhepToi(VaiTro.KhachHang, duongDan));

    [Theory]
    [InlineData("//evil.com")]
    [InlineData("/\\evil.com")]
    [InlineData("http://evil.com")]
    [InlineData("https://evil.com/admin")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    [InlineData(null)]
    public void DuongDanNgoai_KhongBaoGioDuocPhep(string? duongDan)
        => Assert.False(ChuyenHuongHelper.DuocPhepToi(VaiTro.QuanTri, duongDan));

    [Theory]
    [InlineData("/administrator")]
    [InlineData("/soat-ve-info")]
    [InlineData("/admin-panel")]
    public void ChiKhopTheoRanhGioiDuongDan(string duongDan)
    {
        // Không phải "/admin" hay "/admin/..." -> không tính là khu nội bộ
        Assert.True(ChuyenHuongHelper.DuocPhepToi(VaiTro.KhachHang, duongDan));
        Assert.False(ChuyenHuongHelper.DuocPhepToi(VaiTro.SoatVe, duongDan));
    }
}

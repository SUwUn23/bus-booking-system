using BusBooking.Web.Controllers;
using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Tài khoản quản trị đọc từ cấu hình.
///
/// <para>
/// Trước đây <see cref="AdminOptions"/> chỉ giữ MỘT tài khoản, nên muốn thêm
/// người quản trị thứ hai thì phải ghi đè tài khoản cũ — mất luôn đường đăng
/// nhập của người kia. Các test dưới đây khoá lại hành vi "thêm được, không
/// phá cái cũ", và khoá cả các nhánh từ chối.
/// </para>
/// </summary>
public class AdminOptionsTests
{
    private static string Bam(string matKhau) => PasswordHasher.Hash(matKhau);

    [Fact]
    public void TaiKhoanChinh_VanDangNhapDuoc()
    {
        var opt = new AdminOptions
        {
            TenDangNhap = "admin",
            MatKhauHash = Bam("MatKhauChinh@2026")
        };

        Assert.True(opt.DaCauHinh);
        Assert.True(opt.KiemTra("admin", "MatKhauChinh@2026"));
        Assert.False(opt.KiemTra("admin", "sai"));
    }

    [Fact]
    public void TaiKhoanBoSung_DangNhapDuoc_MaKhongPhaTaiKhoanChinh()
    {
        var opt = new AdminOptions
        {
            TenDangNhap = "admin",
            MatKhauHash = Bam("MatKhauChinh@2026"),
            DanhSach =
            {
                new AdminOptions.TaiKhoanQuanTri
                {
                    TenDangNhap = "quantri",
                    MatKhauHash = Bam("Quantri@2026")
                }
            }
        };

        // Cả hai đều vào được — đây chính là điều bản một-tài-khoản không làm được
        Assert.True(opt.KiemTra("admin", "MatKhauChinh@2026"));
        Assert.True(opt.KiemTra("quantri", "Quantri@2026"));

        // Mật khẩu của tài khoản này không dùng được cho tài khoản kia
        Assert.False(opt.KiemTra("admin", "Quantri@2026"));
        Assert.False(opt.KiemTra("quantri", "MatKhauChinh@2026"));
    }

    [Fact]
    public void TenDangNhap_KhongPhanBietHoaThuong_ThiPhaiPhanBiet()
    {
        var opt = new AdminOptions { TenDangNhap = "admin", MatKhauHash = Bam("x@2026") };

        Assert.False(opt.KiemTra("ADMIN", "x@2026"));
        Assert.False(opt.KiemTra("Admin", "x@2026"));
    }

    [Theory]
    [InlineData("", "x@2026")]
    [InlineData("admin", "")]
    [InlineData("  ", "x@2026")]
    public void TenHoacMatKhauRong_ThiTuChoi(string ten, string mk)
    {
        var opt = new AdminOptions { TenDangNhap = "admin", MatKhauHash = Bam("x@2026") };
        Assert.False(opt.KiemTra(ten, mk));
    }

    [Fact]
    public void ChuaCauHinhGi_ThiKhoaDangNhap()
    {
        var opt = new AdminOptions();

        Assert.False(opt.DaCauHinh);
        Assert.False(opt.KiemTra("admin", "bat-ky"));
    }

    [Fact]
    public void ChiCoTaiKhoanBoSung_VanTinhLaDaCauHinh()
    {
        // Không khai báo tài khoản chính nhưng có DanhSach -> vẫn đăng nhập được
        var opt = new AdminOptions
        {
            DanhSach =
            {
                new AdminOptions.TaiKhoanQuanTri
                {
                    TenDangNhap = "quantri",
                    MatKhauHash = Bam("Quantri@2026")
                }
            }
        };

        Assert.True(opt.DaCauHinh);
        Assert.True(opt.KiemTra("quantri", "Quantri@2026"));
    }

    [Fact]
    public void MotTaiKhoanDungChuTran_ThiBaoLaKhongPhaiToanBoHash()
    {
        // DungMatKhauHash dùng để cảnh báo lúc khởi động: chỉ cần MỘT tài khoản
        // dùng mật khẩu chữ trần là phải cảnh báo.
        var opt = new AdminOptions
        {
            TenDangNhap = "admin",
            MatKhauHash = Bam("a@2026"),
            DanhSach =
            {
                new AdminOptions.TaiKhoanQuanTri { TenDangNhap = "quantri", MatKhau = "chu-tran" }
            }
        };

        Assert.False(opt.DungMatKhauHash);
        Assert.True(opt.KiemTra("quantri", "chu-tran"));
    }

    [Fact]
    public void TaiKhoanThieuMatKhau_ThiBiBoQua()
    {
        var opt = new AdminOptions
        {
            DanhSach =
            {
                new AdminOptions.TaiKhoanQuanTri { TenDangNhap = "thieu" }
            }
        };

        Assert.False(opt.DaCauHinh);
        Assert.False(opt.KiemTra("thieu", "bat-ky"));
    }
}

using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Kiểm thử quy tắc xếp lịch của xe. Đây là logic quyết định "chuyến này có
/// được xếp cho xe này không" — trước đây bị chép làm hai bản khác nhau trong
/// AdminController nên màn hình danh sách và form thêm chuyến báo lệch nhau.
/// </summary>
public class LichChayTests
{
    [Fact]
    public void ThoiGianChiemCho_TuyenChuaKhaiBao_DungMacDinh()
    {
        // 180 phút chạy × 2 chiều + 30 phút quay đầu
        Assert.Equal(390, LichChay.ThoiGianChiemCho(null, 30));
    }

    [Fact]
    public void ThoiGianChiemCho_TuyenQuaNgan_LaySan30Phut()
    {
        // Tuyến 10 phút vẫn phải tính 30 phút mỗi lượt
        Assert.Equal(90, LichChay.ThoiGianChiemCho(10, 30));
    }

    [Fact]
    public void ThoiGianChiemCho_KhongCoQuayDau()
    {
        Assert.Equal(240, LichChay.ThoiGianChiemCho(120, 0));
    }

    [Fact]
    public void ThoiGianChiemCho_QuayDauAm_KhongTruThoiGian()
    {
        Assert.Equal(240, LichChay.ThoiGianChiemCho(120, -100));
    }

    [Fact]
    public void Chung_HaiChuyenCachNhau_KhongTrung()
    {
        var a = new DateTime(2026, 10, 28, 8, 0, 0);
        var b = new DateTime(2026, 10, 28, 14, 30, 0);   // đúng lúc a kết thúc

        Assert.False(LichChay.Chung(a, a.AddHours(6).AddMinutes(30), b, b.AddHours(6)));
    }

    [Fact]
    public void Chung_ChuyenSauBatDauTruocKhiChuyenTruocKetThuc_LaTrung()
    {
        var a = new DateTime(2026, 10, 28, 8, 0, 0);
        var b = new DateTime(2026, 10, 28, 14, 0, 0);    // sớm hơn 30 phút

        Assert.True(LichChay.Chung(a, a.AddHours(6).AddMinutes(30), b, b.AddHours(6)));
    }

    [Fact]
    public void Chung_ChuyenQuaDem_VanPhatHien()
    {
        // Chuyến 22:30 hôm trước kéo sang 05:00 hôm sau; chuyến 04:00 hôm sau chồng lên
        var dem = new DateTime(2026, 10, 28, 22, 30, 0);
        var som = new DateTime(2026, 10, 29, 4, 0, 0);

        Assert.True(LichChay.Chung(dem, dem.AddHours(6).AddMinutes(30), som, som.AddHours(6)));
    }

    [Fact]
    public void Khoang_TinhDungBatDauVaKetThuc()
    {
        var (batDau, ketThuc) = LichChay.Khoang(
            new DateOnly(2026, 11, 1), new TimeOnly(7, 15), 120, 30);

        Assert.Equal(new DateTime(2026, 11, 1, 7, 15, 0), batDau);
        Assert.Equal(new DateTime(2026, 11, 1, 11, 45, 0), ketThuc);   // 120×2 + 30 = 270 phút
    }

    [Fact]
    public void Khoang_TuyenDaiHon24Gio_ChiemSangNgayHomsau()
    {
        // Tuyến 14 giờ: 14×2 + 0.5 = 28.5 giờ -> chuyến hôm nay chiếm sang hôm sau
        var (batDau, ketThuc) = LichChay.Khoang(
            new DateOnly(2026, 11, 1), new TimeOnly(20, 0), 840, 30);

        Assert.True(ketThuc > batDau.AddDays(1));
    }
}

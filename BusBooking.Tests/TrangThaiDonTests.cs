using BusBooking.Web.Models;

namespace BusBooking.Tests;

/// <summary>
/// Trạng thái đơn là "nguồn sự thật" cho tiền và ghế. Các hằng số này thay cho
/// số trần rải khắp code, nên phải khoá lại bằng test để không ai đổi nhầm.
/// </summary>
public class TrangThaiDonTests
{
    [Fact]
    public void GiaTriKhongDuocDoi()
    {
        // Đổi số là phải sửa cả CSDL (CK_DatCho_TrangThai) và báo cáo
        Assert.Equal(0, TrangThaiDon.ChoThanhToan);
        Assert.Equal(1, TrangThaiDon.DaThanhToan);
        Assert.Equal(2, TrangThaiDon.DaHuy);
        Assert.Equal(3, TrangThaiDon.HetHan);
        Assert.Equal(4, TrangThaiDon.ChoThuTaiXe);
        Assert.Equal(5, TrangThaiDon.KhongDen);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void DaKetThuc_DungVoiDonKhongConHieuLuc(byte trangThai)
        => Assert.True(TrangThaiDon.DaKetThuc(trangThai));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void DaKetThuc_SaiVoiDonConHieuLuc(byte trangThai)
        => Assert.False(TrangThaiDon.DaKetThuc(trangThai));

    [Fact]
    public void DonThuTaiXe_ChuaTinhLaDaThanhToan()
    {
        // Đây là điểm mấu chốt: đơn trả tiền tại xe KHÔNG được coi là đã thu tiền,
        // nếu không báo cáo doanh thu sẽ thổi phồng.
        Assert.NotEqual(TrangThaiDon.DaThanhToan, TrangThaiDon.ChoThuTaiXe);
        Assert.False(TrangThaiDon.DaKetThuc(TrangThaiDon.ChoThuTaiXe));
    }

    [Fact]
    public void Nhan_MoiTrangThaiDeuCoChu()
    {
        for (byte t = 0; t <= 5; t++)
        {
            Assert.False(string.IsNullOrWhiteSpace(TrangThaiDon.Nhan(t)));
            Assert.StartsWith("badge-", TrangThaiDon.Badge(t));
        }
    }

    [Fact]
    public void PhuongThuc_HaiGiaTriPhanBiet()
    {
        Assert.NotEqual(PhuongThucThanhToan.Online, PhuongThucThanhToan.TaiXe);
        Assert.Equal("Tiền mặt tại xe", PhuongThucThanhToan.Nhan(PhuongThucThanhToan.TaiXe));
    }
}

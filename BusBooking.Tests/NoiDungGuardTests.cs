using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Kiểm thử bộ lọc nội dung đánh giá.
///
/// Hai điều phải cùng đúng: chặn được câu lăng mạ, và KHÔNG chặn nhầm tiếng
/// Việt thường ngày. Bỏ dấu làm "các" thành "cac", "buổi" thành "buoi",
/// "lớn" thành "lon", "người" thành "nguoi" — nếu so khớp chuỗi con thì mọi
/// bình luận bình thường đều bị chặn.
/// </summary>
public class NoiDungGuardTests
{
    [Theory]
    [InlineData("djtme the anh")]
    [InlineData("thg ngu the anh")]
    [InlineData("Đjt mẹ mày")]
    [InlineData("con chó này")]
    [InlineData("what the fuck")]
    [InlineData("đồ ngu")]
    public void CoTuTuc_ChanCauLangMa(string noiDung)
        => Assert.True(NoiDungGuard.CoTuTuc(noiDung), $"Phải chặn: {noiDung}");

    [Theory]
    [InlineData("Xe sạch sẽ, tài xế thân thiện, chạy đúng giờ.")]
    [InlineData("Các tuyến đều đúng giờ, giá cả hợp lý.")]
    [InlineData("Buổi sáng khởi hành sớm, lớn tuổi vẫn thoải mái.")]
    [InlineData("Người soát vé nhiệt tình, ngồi êm.")]
    [InlineData("Đi đêm hơi ồn một chút nhưng chấp nhận được.")]
    [InlineData("")]
    [InlineData(null)]
    public void CoTuTuc_KhongChanTiengVietBinhThuong(string? noiDung)
        => Assert.False(NoiDungGuard.CoTuTuc(noiDung), $"Không được chặn: {noiDung}");

    [Fact]
    public void ChuanHoa_BoDauVaHaChuThuong()
        => Assert.Equal("dang ky ve xe", NoiDungGuard.ChuanHoa("  Đăng   ký Vé Xe  "));

    [Fact]
    public void ChuanHoa_GiuNguyenSoHieu()
        => Assert.Equal("xe 45 cho", NoiDungGuard.ChuanHoa("Xe 45 chỗ"));
}

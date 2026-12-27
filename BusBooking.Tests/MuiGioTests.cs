using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Giờ nghiệp vụ phải luôn là giờ Việt Nam, không phụ thuộc máy chủ đặt ở đâu.
/// </summary>
public class MuiGioTests
{
    [Fact]
    public void Now_LechUtcDung7Gio()
    {
        var lech = MuiGio.Now - DateTime.UtcNow;

        // Cho phép sai số 2 phút do thời điểm lấy hai mốc
        Assert.InRange(lech.TotalMinutes, 7 * 60 - 2, 7 * 60 + 2);
    }

    [Fact]
    public void HomNay_KhopVoiNgayCuaNow()
    {
        // Hai lần đọc là hai thời điểm khác nhau -> chỉ so sánh ngày, cho phép
        // trôi qua nửa đêm (cực hiếm) bằng cách kiểm tra cả ngày kề.
        var now = MuiGio.Now;
        var homNay = MuiGio.HomNay;

        Assert.True(homNay == DateOnly.FromDateTime(now)
                    || homNay == DateOnly.FromDateTime(now).AddDays(1));
    }

    [Fact]
    public void BayGio_LaGioHopLe()
    {
        var bayGio = MuiGio.BayGio;

        Assert.InRange(bayGio.Hour, 0, 23);
        Assert.InRange(bayGio.Minute, 0, 59);
    }
}

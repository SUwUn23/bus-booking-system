using Microsoft.Extensions.Caching.Memory;
using BusBooking.Web.Models;

namespace BusBooking.Web.Services;

/// <summary>
/// Giữ tạm dữ liệu đăng ký trong lúc chờ OTP.
///
/// Vì sao: khi số điện thoại đã có hồ sơ cũ, luồng đăng ký phải gửi OTP rồi
/// render lại form. Trước đây form render lại với ô mật khẩu TRỐNG, buộc khách
/// nhập lại mật khẩu + xác nhận từ trí nhớ — đúng lúc họ đang chờ mã, và là
/// chỗ rơi nhiều nhất của luồng đăng ký. Giờ mật khẩu ở lại phía máy chủ,
/// client chỉ giữ một token ngẫu nhiên.
///
/// Chỉ lưu trong bộ nhớ, TTL 10 phút, xoá ngay khi đăng ký xong.
/// </summary>
public sealed class DangKyTamStore
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private readonly IMemoryCache _cache;

    public DangKyTamStore(IMemoryCache cache) => _cache = cache;

    public sealed record BanSao(
        string HoTen,
        string SoDienThoai,
        string? Email,
        string MatKhau,
        string XacNhanMatKhau);

    public string Luu(DangKyVm vm)
    {
        var token = Guid.NewGuid().ToString("N");
        _cache.Set(Khoa(token),
            new BanSao(vm.HoTen, vm.SoDienThoai, vm.Email, vm.MatKhau, vm.XacNhanMatKhau),
            Ttl);
        return token;
    }

    public BanSao? Lay(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        return _cache.TryGetValue(Khoa(token), out BanSao? banSao) ? banSao : null;
    }

    public void Xoa(string? token)
    {
        if (!string.IsNullOrWhiteSpace(token)) _cache.Remove(Khoa(token));
    }

    private static string Khoa(string token) => "dangky-tam:" + token;
}

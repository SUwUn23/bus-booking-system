using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;

namespace BusBooking.Web.Services;

/// <summary>
/// OTP giả lập cho bước "nhận hồ sơ cũ" khi đăng ký bằng số điện thoại đã có
/// sẵn nhưng chưa đặt mật khẩu. Mã 6 số hết hạn sau 5 phút, lưu trong bộ nhớ
/// và ghi ra log + App_Data/otp để demo (production thay bằng SMS/email thật).
/// </summary>
public interface IOtpService
{
    Task<string> GuiOtpAsync(string soDienThoai, CancellationToken ct = default);
    bool XacThuc(string soDienThoai, string otp);
}

public sealed class OtpService : IOtpService
{
    private readonly IMemoryCache _cache;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<OtpService> _log;

    public OtpService(IMemoryCache cache, IWebHostEnvironment env, ILogger<OtpService> log)
    {
        _cache = cache;
        _env = env;
        _log = log;
    }

    public async Task<string> GuiOtpAsync(string soDienThoai, CancellationToken ct = default)
    {
        var phone = (soDienThoai ?? "").Trim();
        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        _cache.Set($"otp:{phone}", otp, TimeSpan.FromMinutes(5));

        _log.LogWarning("OTP cho {Phone}: {Otp} (hết hạn sau 5 phút)", phone, otp);

        // Demo: lưu ra file để xem khi chưa có SMS/email thật
        var thuMuc = Path.Combine(_env.ContentRootPath, "App_Data", "otp");
        Directory.CreateDirectory(thuMuc);

        await File.WriteAllTextAsync(Path.Combine(thuMuc, $"{phone}.txt"),
            $"OTP cho {phone}: {otp}\nHết hạn sau 5 phút.", ct);

        return otp;
    }

    public bool XacThuc(string soDienThoai, string otp)
    {
        var phone = (soDienThoai ?? "").Trim();

        if (!_cache.TryGetValue($"otp:{phone}", out string? ma) || ma is null)
            return false;

        if (!string.Equals(ma, (otp ?? "").Trim(), StringComparison.Ordinal))
            return false;

        _cache.Remove($"otp:{phone}");
        return true;
    }
}

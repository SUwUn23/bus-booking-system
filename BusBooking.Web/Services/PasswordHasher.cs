using System.Security.Cryptography;

namespace BusBooking.Web.Services;

/// <summary>
/// Băm mật khẩu bằng PBKDF2-SHA256 (chuẩn của .NET, không cần thư viện ngoài).
/// Định dạng lưu: "{iterations}.{saltBase64}.{hashBase64}"
/// - Salt ngẫu nhiên 16 byte cho mỗi tài khoản -> cùng mật khẩu cho ra hash khác nhau.
/// - So sánh bằng FixedTimeEquals để chống timing attack.
/// - Số vòng lặp theo khuyến nghị OWASP 2023 cho PBKDF2-SHA256: 600.000.
///   Hash cũ (100.000) vẫn xác thực được vì số vòng lặp đọc từ chính chuỗi đã lưu,
///   và sẽ được băm lại ở lần đăng nhập kế tiếp (xem <see cref="CanRehash"/>).
/// </summary>
public static class PasswordHasher
{
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    /// <summary>
    /// Hash đã lưu dùng ít vòng lặp hơn hiện tại (hoặc sai định dạng) -> nên băm lại
    /// ngay sau khi xác thực thành công, để nâng dần toàn bộ tài khoản lên chuẩn mới.
    /// </summary>
    public static bool CanRehash(string? daLuu)
    {
        if (string.IsNullOrWhiteSpace(daLuu)) return false;

        var phan = daLuu.Split('.');
        if (phan.Length != 3) return true;                  // định dạng lạ -> thay
        if (!int.TryParse(phan[0], out var iterations)) return true;

        return iterations < Iterations;
    }

    public static string Hash(string matKhau)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            matKhau, salt, Iterations, HashAlgorithmName.SHA256, KeySize);

        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public static bool Verify(string matKhau, string? daLuu)
    {
        if (string.IsNullOrWhiteSpace(daLuu)) return false;

        var phan = daLuu.Split('.');
        if (phan.Length != 3) return false;
        if (!int.TryParse(phan[0], out var iterations) || iterations <= 0) return false;

        try
        {
            var salt = Convert.FromBase64String(phan[1]);
            var mongDoi = Convert.FromBase64String(phan[2]);

            var thucTe = Rfc2898DeriveBytes.Pbkdf2(
                matKhau, salt, iterations, HashAlgorithmName.SHA256, mongDoi.Length);

            return CryptographicOperations.FixedTimeEquals(thucTe, mongDoi);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

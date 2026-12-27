using System.Security.Cryptography;
using System.Text;
using QRCoder;

namespace BusBooking.Web.Services;

public sealed class QrCodeService
{
    /// <summary>Sinh ảnh QR dạng PNG. PngByteQRCode không cần System.Drawing.</summary>
    public byte[] TaoPng(string noiDung, int pixelsPerModule = 8)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(noiDung, QRCodeGenerator.ECCLevel.Q,
                                                forceUtf8: true, utf8BOM: false);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }

    /// <summary>Payload QR = URL có chữ ký HMAC (quét bằng điện thoại là mở được).</summary>
    public string TaoPayloadVe(Guid maVeDienTu, string maDon, string publicUrl, string signingKey)
    {
        var raw = $"{maVeDienTu:N}.{maDon}";
        var sig = ChuKy(raw, signingKey);
        return $"{publicUrl.TrimEnd('/')}/ve/xac-thuc/{raw}?sig={sig}";
    }

    public static string ChuKy(string raw, string key)
        => Convert.ToHexString(
               HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(raw)))[..16];

    public static bool KiemTraChuKy(string raw, string sig, string key)
        => string.Equals(ChuKy(raw, key), sig, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Lấy <c>MaVeDienTu</c> từ payload QR sau khi xác thực chữ ký.
    /// Trả <c>null</c> nếu chữ ký sai hoặc nội dung không đúng định dạng — dùng để
    /// bảo đảm vé bị soát đúng là vé mà mã QR đại diện.
    /// </summary>
    public static Guid? MaVeTuPayload(string raw, string sig, string key)
    {
        if (string.IsNullOrWhiteSpace(raw) || !KiemTraChuKy(raw, sig, key))
            return null;

        var phan = raw.Split('.');
        if (phan.Length != 2 || !Guid.TryParseExact(phan[0], "N", out var ma))
            return null;

        return ma;
    }
}

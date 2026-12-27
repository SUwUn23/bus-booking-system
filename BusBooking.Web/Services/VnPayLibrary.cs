using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BusBooking.Web.Services;

public sealed class VnPayOptions
{
    /// <summary>"VnPay" = gọi cổng thật, "Simulator" = cổng giả lập (chỉ dùng khi phát triển).</summary>
    public string Provider { get; set; } = "VnPay";

    public string TmnCode { get; set; } = "";
    public string HashSecret { get; set; } = "";

    /// <summary>Trang thanh toán (trình duyệt redirect sang).</summary>
    public string BaseUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";

    /// <summary>API merchant dùng cho hoàn tiền / truy vấn (server-to-server).</summary>
    public string ApiUrl { get; set; } = "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";

    public string ReturnUrl { get; set; } = "";
    public string Version { get; set; } = "2.1.0";
    public string CurrCode { get; set; } = "VND";
    public string Locale { get; set; } = "vn";

    /// <summary>Thời gian sống của link thanh toán (phút).</summary>
    public int ExpireMinutes { get; set; } = 15;

    public bool DaCauHinh => !string.IsNullOrWhiteSpace(TmnCode)
                             && !string.IsNullOrWhiteSpace(HashSecret);

    /// <summary>
    /// Có được gọi cổng thật hay không. Phải cấu hình đủ mã VÀ không bị
    /// ép về chế độ giả lập — tránh trường hợp production lỡ tay đánh dấu
    /// đơn "đã thanh toán" mà không có đồng tiền nào chuyển.
    /// </summary>
    public bool DungCongThat =>
        DaCauHinh && !string.Equals(Provider, "Simulator", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Sinh chuỗi ký và URL theo đặc tả VNPay 2.1.0.
///
/// Hai kiểu ký khác nhau, KHÔNG dùng lẫn:
///  - Trang thanh toán (vpcpay): sắp xếp tham số theo alphabet (Ordinal),
///    nối bằng '&amp;', giá trị UrlEncode, rồi HMAC-SHA512.
///  - API merchant (refund / querydr): nối giá trị bằng '|' theo ĐÚNG thứ tự
///    trường mà tài liệu quy định, rồi HMAC-SHA512.
/// </summary>
public sealed class VnPayLibrary
{
    // SortedList + StringComparer.Ordinal = sắp xếp ASCII, đúng yêu cầu VNPay
    private readonly SortedList<string, string> _data = new(StringComparer.Ordinal);

    public void AddRequestData(string key, string? value)
    {
        if (!string.IsNullOrEmpty(value)) _data[key] = value;
    }

    public string CreateRequestUrl(string baseUrl, string hashSecret)
    {
        var query = string.Join("&", _data
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{kv.Key}={WebUtility.UrlEncode(kv.Value)}"));

        return $"{baseUrl}?{query}&vnp_SecureHash={HmacSha512(hashSecret, query)}";
    }

    public static bool ValidateSignature(IReadOnlyDictionary<string, string> query,
                                         string hashSecret, out string thongBao)
    {
        thongBao = string.Empty;

        if (!query.TryGetValue("vnp_SecureHash", out var received) || string.IsNullOrEmpty(received))
        {
            thongBao = "Thiếu vnp_SecureHash.";
            return false;
        }

        var data = new SortedList<string, string>(StringComparer.Ordinal);
        foreach (var kv in query)
        {
            if (kv.Key.StartsWith("vnp_SecureHash", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(kv.Value)) continue;
            data[kv.Key] = kv.Value;
        }

        /* PHẢI dùng WebUtility.UrlEncode, KHÔNG dùng HttpUtility.UrlEncode:
           hai hàm này cho ra chuỗi khác nhau ở KIỂU CHỮ HEX.
             WebUtility.UrlEncode("https://x") -> https%3A%2F%2Fx   (CHỮ HOA)
             HttpUtility.UrlEncode("https://x") -> https%3a%2f%2fx  (chữ thường)
           VNPay tính lại chữ ký bằng bộ mã hóa phía họ (chữ HOA), nên chỉ cần
           lệch một ký tự là cổng trả "Sai chữ ký" (mã 70) ngay trước bước nhập
           thẻ. vnp_ReturnUrl luôn có ':' và '/' nên lỗi này xảy ra 100% số lần.
           Cũng không dùng Uri.EscapeDataString (mã hóa dấu cách thành %20). */
        var raw = string.Join("&", data.Select(kv => $"{kv.Key}={WebUtility.UrlEncode(kv.Value)}"));

        if (!string.Equals(HmacSha512(hashSecret, raw), received, StringComparison.OrdinalIgnoreCase))
        {
            thongBao = "Sai chữ ký (vnp_SecureHash không khớp).";
            return false;
        }

        return true;
    }

    public static string HmacSha512(string key, string input)
    {
        using var hmac = new HMACSHA512(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }

    /// <summary>Nối các trường bằng '|' rồi ký — dùng cho API merchant.</summary>
    public static string KyTheoThuTu(string hashSecret, params string?[] fields)
        => HmacSha512(hashSecret, string.Join("|", fields.Select(f => f ?? string.Empty)));

    /* ---------------------------------------------------------------------
       LỆNH HOÀN TIỀN  (vnp_Command = "refund")
       Thứ tự trường ký theo tài liệu VNPay:
         RequestId|Version|Command|TmnCode|TransactionType|TxnRef|Amount|
         TransactionNo|TransactionDate|CreateBy|CreateDate|IpAddr|OrderInfo
       --------------------------------------------------------------------- */
    public static string TaoLenhHoanTien(
        VnPayOptions opt, string maTxnRef, long soTienNhan100, string? maGiaoDichNH,
        DateTime thoiGianGiaoDichGoc, decimal soTienHoan, bool hoanToanPhan,
        string ip, string nguoiTao, string orderInfo)
    {
        var requestId = Guid.NewGuid().ToString("N")[..16];
        var createDate = MuiGio.Now.ToString("yyyyMMddHHmmss");
        var transDate = thoiGianGiaoDichGoc.ToString("yyyyMMddHHmmss");
        var amount = ((long)(soTienHoan * 100)).ToString(CultureInfo.InvariantCulture);

        // "02" = hoàn toàn phần, "03" = hoàn một phần
        var transType = hoanToanPhan ? "02" : "03";
        var info = BoDau(orderInfo);

        var secureHash = KyTheoThuTu(opt.HashSecret,
            requestId, opt.Version, "refund", opt.TmnCode, transType,
            maTxnRef, amount, maGiaoDichNH ?? "", transDate,
            nguoiTao, createDate, ip, info);

        var payload = new
        {
            vnp_RequestId = requestId,
            vnp_Version = opt.Version,
            vnp_Command = "refund",
            vnp_TmnCode = opt.TmnCode,
            vnp_TransactionType = transType,
            vnp_TxnRef = maTxnRef,
            vnp_Amount = amount,
            vnp_TransactionNo = maGiaoDichNH ?? "",
            vnp_TransactionDate = transDate,
            vnp_CreateBy = nguoiTao,
            vnp_CreateDate = createDate,
            vnp_IpAddr = ip,
            vnp_OrderInfo = info,
            vnp_SecureHash = secureHash
        };

        return JsonSerializer.Serialize(payload);
    }

    /* ---------------------------------------------------------------------
       LỆNH TRUY VẤN  (vnp_Command = "querydr")
         RequestId|Version|Command|TmnCode|TxnRef|TransactionNo|
         TransactionDate|CreateDate|IpAddr|OrderInfo
       --------------------------------------------------------------------- */
    public static string TaoLenhTruyVan(
        VnPayOptions opt, string maTxnRef, string? maGiaoDichNH,
        DateTime thoiGianGiaoDich, string ip, string orderInfo)
    {
        var requestId = Guid.NewGuid().ToString("N")[..16];
        var createDate = MuiGio.Now.ToString("yyyyMMddHHmmss");
        var transDate = thoiGianGiaoDich.ToString("yyyyMMddHHmmss");
        var info = BoDau(orderInfo);

        var secureHash = KyTheoThuTu(opt.HashSecret,
            requestId, opt.Version, "querydr", opt.TmnCode,
            maTxnRef, maGiaoDichNH ?? "", transDate, createDate, ip, info);

        var payload = new
        {
            vnp_RequestId = requestId,
            vnp_Version = opt.Version,
            vnp_Command = "querydr",
            vnp_TmnCode = opt.TmnCode,
            vnp_TxnRef = maTxnRef,
            vnp_TransactionNo = maGiaoDichNH ?? "",
            vnp_TransactionDate = transDate,
            vnp_CreateDate = createDate,
            vnp_IpAddr = ip,
            vnp_OrderInfo = info,
            vnp_SecureHash = secureHash
        };

        return JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// VNPay từ chối vnp_OrderInfo có dấu tiếng Việt và một số ký tự đặc biệt.
    /// Bỏ dấu + chỉ giữ chữ/số/khoảng trắng để lệnh không bị trả về lỗi 03.
    /// </summary>
    public static string BoDau(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Thanh toan ve xe BusBooking";

        var normalized = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);

        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;

            sb.Append(ch switch
            {
                'đ' => 'd',
                'Đ' => 'D',
                _ => ch
            });
        }

        var ketQua = new string(sb.ToString().Normalize(NormalizationForm.FormC)
            .Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_')
            .ToArray());

        // gộp khoảng trắng liên tiếp, cắt còn 200 ký tự
        ketQua = string.Join(' ', ketQua.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        return ketQua.Length > 200 ? ketQua[..200] : ketQua;
    }
}

public static class VnPayResponseCode
{
    public static string MoTa(string code) => code switch
    {
        "00" => "Giao dịch thành công",
        "07" => "Trừ tiền thành công nhưng giao dịch bị nghi ngờ gian lận",
        "09" => "Thẻ/Tài khoản chưa đăng ký InternetBanking",
        "10" => "Xác thực thông tin thẻ/tài khoản không đúng quá 3 lần",
        "11" => "Đã hết hạn chờ thanh toán",
        "12" => "Thẻ/Tài khoản bị khóa",
        "13" => "Sai mật khẩu OTP",
        "24" => "Khách hàng hủy giao dịch",
        "51" => "Tài khoản không đủ số dư",
        "65" => "Vượt quá hạn mức giao dịch trong ngày",
        "75" => "Ngân hàng đang bảo trì",
        "91" => "Không tìm thấy giao dịch",
        "94" => "Giao dịch đã được hoàn trước đó",
        "95" => "Giao dịch không hợp lệ để hoàn",
        _    => "Giao dịch không thành công"
    };
}

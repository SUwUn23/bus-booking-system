using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Khóa lại cách ký URL thanh toán VNPay.
///
/// <para>
/// "Sai chữ ký" là lỗi tốn thời gian nhất khi tích hợp VNPay, vì nó không nói
/// gì về nguyên nhân. Bài test này chốt 4 điều mà đặc tả VNPay 2.1.0 yêu cầu,
/// để sau này sửa code mà lỡ đổi thì biết ngay:
/// </para>
/// <list type="number">
///   <item>Tham số sắp xếp theo alphabet Ordinal (ASCII).</item>
///   <item>Giá trị được UrlEncode, dấu cách thành '+'.</item>
///   <item>Chữ ký = HMAC-SHA512 của chuỗi query CHƯA có vnp_SecureHash.</item>
///   <item>Chữ ký là hex thường, 128 ký tự.</item>
/// </list>
/// </summary>
public class VnPayKyTests
{
    private const string BaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    private const string Secret = "IIPKRJNJZMAYLXWRMURSZCWGRSPPYAJZ";

    private static VnPayLibrary TaoDuLieu()
    {
        var lib = new VnPayLibrary();
        lib.AddRequestData("vnp_Version", "2.1.0");
        lib.AddRequestData("vnp_Command", "pay");
        lib.AddRequestData("vnp_TmnCode", "EXWUKWOZ");
        lib.AddRequestData("vnp_Amount", "29000000");
        lib.AddRequestData("vnp_CurrCode", "VND");
        lib.AddRequestData("vnp_Locale", "vn");
        lib.AddRequestData("vnp_OrderType", "other");
        lib.AddRequestData("vnp_OrderInfo", "Thanh toan ve xe don BK261028ABCDEF");
        lib.AddRequestData("vnp_ReturnUrl", "https://busbooking2026.runasp.net/thanh-toan/vnpay-return");
        lib.AddRequestData("vnp_TxnRef", "BK261028ABCDEF_20261028061004123");
        lib.AddRequestData("vnp_IpAddr", "127.0.0.1");
        return lib;
    }

    private static string TachQuery(string url)
    {
        var q = url[(url.IndexOf('?') + 1)..];
        var i = q.LastIndexOf("&vnp_SecureHash=", StringComparison.Ordinal);
        return q[..i];
    }

    [Fact]
    public void ThamSo_DuocSapXepTheoAlphabet()
    {
        var url = TaoDuLieu().CreateRequestUrl(BaseUrl, Secret);
        var keys = TachQuery(url).Split('&').Select(p => p.Split('=')[0]).ToList();

        Assert.Equal(keys.OrderBy(k => k, StringComparer.Ordinal), keys);
    }

    [Fact]
    public void ChuKy_LaHmacCuaChuoiQueryChuaCoSecureHash()
    {
        var url = TaoDuLieu().CreateRequestUrl(BaseUrl, Secret);
        var query = TachQuery(url);
        var sig = url[(url.LastIndexOf("vnp_SecureHash=", StringComparison.Ordinal) + 15)..];

        Assert.Equal(VnPayLibrary.HmacSha512(Secret, query), sig);
        Assert.Equal(128, sig.Length);
        Assert.Equal(sig.ToLowerInvariant(), sig);       // VNPay so sánh hex thường
    }

    [Fact]
    public void GiaTri_DuocUrlEncode_DauCachThanhDauCong()
    {
        var url = TaoDuLieu().CreateRequestUrl(BaseUrl, Secret);
        var query = TachQuery(url);

        // Dấu cách -> '+', không phải %20 (đây là điểm hay bị làm sai)
        Assert.Contains("vnp_OrderInfo=Thanh+toan+ve+xe+don+BK261028ABCDEF", query);

        // ':' và '/' trong ReturnUrl phải được mã hóa
        Assert.Contains("vnp_ReturnUrl=https%3A%2F%2Fbusbooking2026.runasp.net", query);
    }

    /// <summary>
    /// Đây chính là lỗi từng làm VNPay sandbox trả mã 70 ("Sai chữ ký"):
    /// HttpUtility.UrlEncode sinh hex CHỮ THƯỜNG (%3a%2f%2f), còn VNPay tính
    /// chữ ký bằng bộ mã hóa CHỮ HOA (%3A%2F%2F). vnp_ReturnUrl luôn chứa ':'
    /// và '/' nên lần nào cũng lệch. Test này khóa lại yêu cầu chữ HOA.
    /// </summary>
    [Fact]
    public void MaHoaHex_PhaiChuHoa_KhongPhaiChuThuong()
    {
        var query = TachQuery(TaoDuLieu().CreateRequestUrl(BaseUrl, Secret));

        Assert.Contains("%3A%2F%2F", query);          // WebUtility: chữ HOA
        Assert.DoesNotContain("%3a%2f%2f", query);    // HttpUtility: chữ thường
    }

    [Fact]
    public void ThamSoRong_KhongDuocDuaVaoChuoiKy()
    {
        var lib = TaoDuLieu();
        lib.AddRequestData("vnp_BankCode", "");     // rỗng -> phải bị bỏ qua

        var url = lib.CreateRequestUrl(BaseUrl, Secret);

        Assert.DoesNotContain("vnp_BankCode", url);
    }

    [Fact]
    public void Url_KetThucBangSecureHash()
    {
        var url = TaoDuLieu().CreateRequestUrl(BaseUrl, Secret);

        Assert.StartsWith(BaseUrl + "?", url);
        Assert.Contains("&vnp_SecureHash=", url);
    }

    [Fact]
    public void KhoaKhac_ChoChuKyKhac()
    {
        var a = TaoDuLieu().CreateRequestUrl(BaseUrl, Secret);
        var b = TaoDuLieu().CreateRequestUrl(BaseUrl, "mot-khoa-hoan-toan-khac");

        // Cùng tham số -> chuỗi ký giống nhau, chỉ chữ ký khác
        Assert.Equal(TachQuery(a), TachQuery(b));
        Assert.NotEqual(a[(a.LastIndexOf('=') + 1)..], b[(b.LastIndexOf('=') + 1)..]);
    }
}

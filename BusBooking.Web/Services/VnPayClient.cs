using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Services;

public sealed record KetQuaCongThanhToan(
    bool Ok,
    string MaPhanHoi,
    string ThongDiep,
    string? MaGiaoDichCong = null,
    string? DuLieuTho = null);

public interface IVnPayClient
{
    /// <summary>Gọi API hoàn tiền của VNPay (server-to-server).</summary>
    Task<KetQuaCongThanhToan> HoanTienAsync(
        string maTxnRef, decimal soTienHoan, bool hoanToanPhan,
        string? maGiaoDichNH, DateTime thoiGianGiaoDich, string ip,
        CancellationToken ct = default);

    /// <summary>Truy vấn trạng thái một giao dịch (dùng khi đối soát).</summary>
    Task<KetQuaCongThanhToan> TruyVanAsync(
        string maTxnRef, string? maGiaoDichNH, DateTime thoiGianGiaoDich,
        string ip, CancellationToken ct = default);
}

public sealed class VnPayClient : IVnPayClient
{
    private readonly HttpClient _http;
    private readonly VnPayOptions _opt;
    private readonly ILogger<VnPayClient> _log;

    public VnPayClient(HttpClient http, IOptions<VnPayOptions> opt, ILogger<VnPayClient> log)
    {
        _http = http;
        _opt = opt.Value;
        _log = log;
    }

    public Task<KetQuaCongThanhToan> HoanTienAsync(
        string maTxnRef, decimal soTienHoan, bool hoanToanPhan,
        string? maGiaoDichNH, DateTime thoiGianGiaoDich, string ip,
        CancellationToken ct = default)
    {
        if (!_opt.DungCongThat)
            return Task.FromResult(new KetQuaCongThanhToan(false, "CFG",
                "Chưa cấu hình cổng thanh toán."));

        var json = VnPayLibrary.TaoLenhHoanTien(_opt, maTxnRef,
            (long)soTienHoan * 100, maGiaoDichNH, thoiGianGiaoDich,
            soTienHoan, hoanToanPhan, ip, "BusBooking",
            $"Hoan tien don {maTxnRef}");

        return GoiApiAsync(json, "refund", maTxnRef, ct);
    }

    public Task<KetQuaCongThanhToan> TruyVanAsync(
        string maTxnRef, string? maGiaoDichNH, DateTime thoiGianGiaoDich,
        string ip, CancellationToken ct = default)
    {
        if (!_opt.DungCongThat)
            return Task.FromResult(new KetQuaCongThanhToan(false, "CFG",
                "Chưa cấu hình cổng thanh toán."));

        var json = VnPayLibrary.TaoLenhTruyVan(_opt, maTxnRef, maGiaoDichNH,
            thoiGianGiaoDich, ip, $"Truy van don {maTxnRef}");

        return GoiApiAsync(json, "querydr", maTxnRef, ct);
    }

    private async Task<KetQuaCongThanhToan> GoiApiAsync(string json, string lenh,
                                                        string maTxnRef, CancellationToken ct)
    {
        try
        {
            using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var res = await _http.PostAsync(_opt.ApiUrl, content, ct);
            var body = await res.Content.ReadAsStringAsync(ct);

            if (!res.IsSuccessStatusCode)
            {
                _log.LogWarning("VNPay {Lenh} đơn {TxnRef}: HTTP {Status} - {Body}",
                    lenh, maTxnRef, (int)res.StatusCode, body);
                return new KetQuaCongThanhToan(false, ((int)res.StatusCode).ToString(),
                    "Cổng thanh toán không phản hồi hợp lệ.", null, body);
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            string Doc(string ten) =>
                root.TryGetProperty(ten, out var v) ? v.ToString() : string.Empty;

            var maPhanHoi = Doc("vnp_ResponseCode");
            var thongDiep = Doc("vnp_Message");
            var maGiaoDich = Doc("vnp_TransactionNo");

            _log.LogInformation("VNPay {Lenh} đơn {TxnRef}: {Code} - {Msg}",
                lenh, maTxnRef, maPhanHoi, thongDiep);

            return new KetQuaCongThanhToan(maPhanHoi == "00", maPhanHoi,
                string.IsNullOrWhiteSpace(thongDiep) ? VnPayResponseCode.MoTa(maPhanHoi) : thongDiep,
                string.IsNullOrWhiteSpace(maGiaoDich) ? null : maGiaoDich, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _log.LogError(ex, "Không gọi được VNPay {Lenh} cho đơn {TxnRef}", lenh, maTxnRef);
            return new KetQuaCongThanhToan(false, "NET",
                "Không kết nối được cổng thanh toán. Vui lòng thử lại sau.");
        }
        catch (JsonException ex)
        {
            _log.LogError(ex, "VNPay {Lenh} trả về dữ liệu không phải JSON", lenh);
            return new KetQuaCongThanhToan(false, "JSON",
                "Cổng thanh toán trả về dữ liệu không đọc được.");
        }
    }
}

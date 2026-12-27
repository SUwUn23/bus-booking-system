using System.Security.Claims;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>
/// Ghi nhật ký thao tác quản trị. Dùng cho các hành động không thể "undo":
/// hủy đơn, hoàn tiền, hủy chuyến, đổi giá vé, xuất dữ liệu khách hàng.
/// </summary>
public interface IAuditService
{
    /// <param name="nguoiThucHien">
    /// Ghi đè người thực hiện khi không có HttpContext (job nền) — mặc định lấy
    /// từ cookie đăng nhập.
    /// </param>
    Task GhiAsync(string hanhDong, string doiTuong, string? chiTiet = null,
                  CancellationToken ct = default, string? nguoiThucHien = null);
}

public sealed class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<AuditService> _log;

    public AuditService(AppDbContext db, IHttpContextAccessor http, ILogger<AuditService> log)
    {
        _db = db;
        _http = http;
        _log = log;
    }

    public async Task GhiAsync(string hanhDong, string doiTuong, string? chiTiet = null,
                               CancellationToken ct = default, string? nguoiThucHien = null)
    {
        var ctx = _http.HttpContext;
        var user = ctx?.User;

        var ten = nguoiThucHien ?? user?.Identity?.Name;
        var vaiTro = user?.FindFirst(ClaimTypes.Role)?.Value;

        var dong = new AuditLog
        {
            NguoiThucHien = string.IsNullOrWhiteSpace(ten) ? "khong-ro" : ten,
            VaiTro = nguoiThucHien is not null ? "HeThong" : (vaiTro ?? "Khach"),
            HanhDong = hanhDong,
            DoiTuong = doiTuong,
            ChiTiet = chiTiet,
            DiaChiIp = ctx?.Connection.RemoteIpAddress?.ToString(),
            ThoiGian = MuiGio.Now
        };

        try
        {
            _db.AuditLogs.Add(dong);
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            /* Nhật ký không được làm hỏng nghiệp vụ: ghi log ứng dụng thay thế. */
            _log.LogError(ex, "Không ghi được AuditLog {HanhDong} {DoiTuong}", hanhDong, doiTuong);
        }
    }
}

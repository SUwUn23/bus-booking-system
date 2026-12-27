using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>
/// Đánh dấu "không đến" cho đơn trả tiền tại xe mà nhân viên không thu được.
///
/// <para>
/// Đơn thu tại xe giữ ghế vĩnh viễn nên nếu khách bỏ đi thì ghế nằm chết và
/// không ai biết. Job này quét mỗi 10 phút: chuyến đã khởi hành quá
/// <see cref="PhutAnHan"/> phút mà đơn vẫn ở trạng thái "chờ thu tại xe" thì
/// chuyển sang "Không đến" và cộng 1 lần vào hồ sơ khách.
/// </para>
///
/// <para>
/// Từ 2 lần trở lên, khách chỉ còn được thanh toán trực tuyến
/// (xem <c>BookingService.ChonThuTaiXeAsync</c>).
/// </para>
/// </summary>
public sealed class KhongDenWorker : BackgroundService
{
    /// <summary>Sau giờ khởi hành bao lâu thì coi là không đến.</summary>
    public const int PhutAnHan = 60;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<KhongDenWorker> _log;

    public KhongDenWorker(IServiceScopeFactory scopeFactory, ILogger<KhongDenWorker> log)
    {
        _scopeFactory = scopeFactory;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));

        // Chờ 1 phút trước vòng đầu để không tranh việc với lúc khởi động
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                await XuLyAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lỗi khi đánh dấu đơn không đến");
            }
        }
    }

    /// <summary>Tách riêng để test/kiểm tra thủ công gọi được.</summary>
    public static async Task<int> XuLyAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var audit = services.GetRequiredService<IAuditService>();
        var log = services.GetRequiredService<ILogger<KhongDenWorker>>();

        var moc = MuiGio.Now.AddMinutes(-PhutAnHan);
        var mocNgay = DateOnly.FromDateTime(moc);
        var mocGio = TimeOnly.FromDateTime(moc);

        /* Chuyến đã chạy quá 60 phút mà đơn vẫn "chờ thu tại xe". So sánh ngày và
           giờ RIÊNG (không dùng ToDateTime) để SQL Server lọc được, không phải
           kéo cả bảng DatCho về bộ nhớ. */
        var canXuLy = await db.DatChos.AsNoTracking()
            .Where(d => d.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                        && d.TrangThai == TrangThaiDon.ChoThuTaiXe)
            .Join(db.ChuyenXes.AsNoTracking(),
                  d => d.MaChuyen, c => c.MaChuyen,
                  (d, c) => new
                  {
                      d.MaDatCho, d.MaCode, d.MaKhachHang,
                      c.NgayDi, c.GioKhoiHanh
                  })
            .Where(x => x.NgayDi < mocNgay
                        || (x.NgayDi == mocNgay && x.GioKhoiHanh < mocGio))
            .ToListAsync(ct);

        if (canXuLy.Count == 0) return 0;

        var soXuLy = 0;

        foreach (var don in canXuLy)
        {
            // Cập nhật có điều kiện: khách vừa hủy thì bỏ qua
            var affected = await db.DatChos
                .Where(x => x.MaDatCho == don.MaDatCho && x.TrangThai == TrangThaiDon.ChoThuTaiXe)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.TrangThai, TrangThaiDon.KhongDen)
                    .SetProperty(x => x.KhongDen, true)
                    .SetProperty(x => x.NgayCapNhat, MuiGio.Now), ct);

            if (affected == 0) continue;

            await db.KhachHangs
                .Where(k => k.MaKhachHang == don.MaKhachHang)
                .ExecuteUpdateAsync(s => s.SetProperty(k => k.SoLanKhongDen,
                                                       k => k.SoLanKhongDen + 1), ct);

            await audit.GhiAsync("KhongDen", $"DatCho:{don.MaDatCho}",
                $"{don.MaCode} · chuyến {don.GioKhoiHanh:HH\\:mm} {don.NgayDi:dd/MM} · không thu được tiền",
                ct, nguoiThucHien: "he-thong");

            soXuLy++;
        }

        if (soXuLy > 0)
            log.LogInformation("Đánh dấu {So} đơn trả tiền tại xe là không đến", soXuLy);

        return soXuLy;
    }
}

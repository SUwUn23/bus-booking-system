using BusBooking.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>
/// Quét mỗi 30 giây, nhả các ghế "đang giữ" nhưng đã quá hạn thanh toán.
/// Không có job này, khách bỏ ngang bước thanh toán sẽ treo ghế vĩnh viễn.
/// </summary>
public sealed class NhaGheHetHanWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NhaGheHetHanWorker> _log;

    public NhaGheHetHanWorker(IServiceScopeFactory scopeFactory, ILogger<NhaGheHetHanWorker> log)
    {
        _scopeFactory = scopeFactory;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                /* Truyền giờ Việt Nam thay vì để SP dùng SYSDATETIME(): app ghi
                   HetHanGiu bằng MuiGio.Now, nên nếu máy chủ SQL chạy múi giờ
                   khác (thường là UTC) thì điều kiện "HetHanGiu < now" sẽ lệch
                   vài giờ và ghế hết hạn không được nhả. */
                await db.Database.ExecuteSqlRawAsync(
                    "EXEC dbo.sp_NhaGheHetHan @now = {0}",
                    new object[] { MuiGio.Now }, stoppingToken);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lỗi khi dọn ghế hết hạn");
            }
        }
    }
}

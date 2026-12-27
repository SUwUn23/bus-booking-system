using BusBooking.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>
/// Quy tắc xếp lịch của một xe — MỘT chỗ duy nhất, dùng chung cho màn hình
/// danh sách chuyến, form thêm chuyến và form sửa chuyến.
///
/// <para>
/// Trước đây mỗi nơi tự tính một kiểu: <c>KiemTraXeBanAsync</c> dùng
/// <c>Math.Max(phut, 30)</c> còn màn hình danh sách dùng thẳng
/// <c>ThoiGianPhut ?? 180</c> — cùng một chuyến có thể bị báo trùng ở form
/// nhưng không bị tô đỏ ở danh sách (hoặc ngược lại).
/// </para>
///
/// <para>
/// Thời gian xe bận = thời gian chạy × 2 (đi và về) + thời gian quay đầu,
/// tối thiểu 30 phút cho mỗi lượt để xe kịp đón/trả khách.
/// </para>
/// </summary>
public static class LichChay
{
    /// <summary>Thời gian chạy mặc định khi tuyến chưa khai báo.</summary>
    public const int PhutMacDinh = 180;

    /// <summary>Sàn thời gian chạy tối thiểu cho một lượt.</summary>
    public const int PhutToiThieu = 30;

    /// <summary>Thời gian quay đầu mặc định (phút) — có thể đổi trong Cấu hình.</summary>
    public const int QuayDauMacDinh = 30;

    /// <summary>Số phút xe bị chiếm cho một chuyến (cả lượt đi và lượt về).</summary>
    public static int ThoiGianChiemCho(int? phutTuyen, int phutQuayDau)
        => Math.Max(phutTuyen ?? PhutMacDinh, PhutToiThieu) * 2 + Math.Max(phutQuayDau, 0);

    /// <summary>Hai khoảng thời gian có chồng lên nhau không (nửa mở [start, end)).</summary>
    public static bool Chung(DateTime aBatDau, DateTime aKetThuc,
                             DateTime bBatDau, DateTime bKetThuc)
        => aBatDau < bKetThuc && bBatDau < aKetThuc;

    /// <summary>Khoảng thời gian một chuyến chiếm chỗ của xe.</summary>
    public static (DateTime BatDau, DateTime KetThuc) Khoang(DateOnly ngay, TimeOnly gio,
                                                            int? phutTuyen, int phutQuayDau)
    {
        var batDau = ngay.ToDateTime(gio);
        return (batDau, batDau.AddMinutes(ThoiGianChiemCho(phutTuyen, phutQuayDau)));
    }
}

/// <summary>Khoảng thời gian vừa được thêm trong cùng một lượt (chưa lưu CSDL).</summary>
public readonly record struct KhoangDaThem(DateTime BatDau, DateTime KetThuc, string MoTa);

public interface ILichChayService
{
    /// <summary>Thời gian quay đầu đang cấu hình (phút).</summary>
    Task<int> PhutQuayDauAsync(CancellationToken ct = default);

    /// <summary>
    /// Xe có bị kẹt chuyến khác trong khoảng thời gian này không.
    /// Trả về mô tả chuyến đang kẹt, hoặc <c>null</c> nếu rảnh.
    /// </summary>
    /// <param name="daThem">
    /// Các chuyến vừa được thêm trong cùng lượt tạo lặp nhưng CHƯA lưu — nếu chỉ
    /// đọc CSDL thì các ngày trong cùng đợt không nhìn thấy nhau.
    /// </param>
    Task<string?> KiemTraXeBanAsync(int maXe, DateOnly ngay, TimeOnly gio, int? phutTuyen,
                                    int? boQuaMaChuyen, CancellationToken ct = default,
                                    IReadOnlyCollection<KhoangDaThem>? daThem = null);
}

public sealed class LichChayService : ILichChayService
{
    private readonly AppDbContext _db;

    public LichChayService(AppDbContext db) => _db = db;

    public async Task<int> PhutQuayDauAsync(CancellationToken ct = default)
    {
        var raw = await _db.CauHinhs.AsNoTracking()
            .Where(x => x.Khoa == "ThoiGianQuayDau")
            .Select(x => x.GiaTri)
            .FirstOrDefaultAsync(ct);

        return int.TryParse(raw, out var v) && v >= 0 ? v : LichChay.QuayDauMacDinh;
    }

    public async Task<string?> KiemTraXeBanAsync(int maXe, DateOnly ngay, TimeOnly gio,
                                                 int? phutTuyen, int? boQuaMaChuyen,
                                                 CancellationToken ct = default,
                                                 IReadOnlyCollection<KhoangDaThem>? daThem = null)
    {
        var quayDau = await PhutQuayDauAsync(ct);
        var (start, end) = LichChay.Khoang(ngay, gio, phutTuyen, quayDau);

        // Các chuyến vừa thêm trong cùng lượt (chưa lưu) — kiểm tra trước
        if (daThem is { Count: > 0 })
        {
            foreach (var k in daThem)
            {
                if (LichChay.Chung(start, end, k.BatDau, k.KetThuc))
                    return $"Xe đã được xếp chuyến {k.MoTa} trong cùng đợt tạo (cần " +
                           $"{LichChay.ThoiGianChiemCho(phutTuyen, quayDau)} phút cho cả đi và về).";
            }
        }

        /* Lấy rộng ±4 ngày quanh khoảng cần kiểm tra để bắt cả chuyến qua đêm
           (chuyến 23:00 hôm trước vẫn đang chạy sang hôm sau). */
        var ds = await _db.ChuyenXes.AsNoTracking()
            .Where(c => c.MaXe == maXe && c.TrangThai != 0
                        && c.NgayDi >= DateOnly.FromDateTime(start.AddDays(-4))
                        && c.NgayDi <= DateOnly.FromDateTime(end.AddDays(4))
                        && (boQuaMaChuyen == null || c.MaChuyen != boQuaMaChuyen))
            .Select(c => new
            {
                c.NgayDi,
                c.GioKhoiHanh,
                TenTuyen = c.Tuyen.TenTuyen,
                Phut = c.Tuyen.ThoiGianPhut
            })
            .ToListAsync(ct);

        foreach (var c in ds)
        {
            var (cStart, cEnd) = LichChay.Khoang(c.NgayDi, c.GioKhoiHanh, c.Phut, quayDau);

            if (LichChay.Chung(start, end, cStart, cEnd))
            {
                return $"Xe đang kẹt chuyến {c.TenTuyen} khởi hành " +
                       $"{cStart:HH:mm dd/MM} (cần {LichChay.ThoiGianChiemCho(phutTuyen, quayDau)} " +
                       "phút cho cả đi và về).";
            }
        }

        return null;
    }
}

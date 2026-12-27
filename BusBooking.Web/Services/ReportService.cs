using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>
/// Một tháng trên biểu đồ doanh thu.
/// <paramref name="CoGiaoDich"/> phân biệt "tháng không có giao dịch nào" với
/// "tháng có giao dịch nhưng doanh thu thuần bằng 0" (ví dụ thu 10tr rồi hoàn đủ
/// 10tr). Không có cờ này thì cả hai đều vẽ thành cột 0 và người xem hiểu sai.
/// </summary>
public sealed record DoanhThuThangDto(int Thang, decimal DoanhThu, int SoDon,
                                       decimal DaHoan = 0, bool CoGiaoDich = false);

public sealed record LapDayDto(int MaTuyen, string TenTuyen, string Ngay,
                               int TongGhe, int GheDaBan, double TiLe,
                               int GheDaThanhToan = 0);

public sealed record LapDayTuyenDto(int MaTuyen, string TenTuyen,
                                    int TongGhe, int GheDaBan, double TiLe);

public sealed record KpiDto(decimal DoanhThuThangNay, int DonThangNay, int VeThangNay,
                            /// <summary>Tỷ lệ lấp đầy 7 NGÀY TỚI — cùng phía với biểu đồ.</summary>
                            double TiLeLapDay, int ChuyenSapChay, int DonChoThanhToan,
                            /// <summary>Tỷ lệ lấp đầy 7 ngày ĐÃ CHẠY, để đối chiếu.</summary>
                            double TiLeLapDayQuaKhu = 0, int ChoHoanTay = 0,
                            decimal DaHoanThangNay = 0,
                            /// <summary>Tiền mặt dự kiến thu tại xe của các đơn còn hiệu lực.</summary>
                            decimal ChoThuTaiXe = 0,
                            int SoDonChoThuTaiXe = 0,
                            /// <summary>Doanh thu thuần tháng trước, để so sánh.</summary>
                            decimal DoanhThuThangTruoc = 0,
                            /// <summary>% tăng/giảm so với tháng trước. null = tháng trước không có doanh thu.</summary>
                            double? TiLeTangTruong = null);

/// <summary>Một dòng trong bảng "Top tuyến theo doanh thu".</summary>
public sealed record TopTuyenDto(int MaTuyen, string TenTuyen, decimal DoanhThu, int SoVe, int SoChuyen);

/// <summary>Một dòng trong bảng "Top xe theo tỷ lệ lấp đầy".</summary>
public sealed record TopXeDto(int MaXe, string BienSo, string LoaiXe,
                              int TongGhe, int GheDaBan, double TiLe);

/// <summary>Số liệu vận hành: đơn huỷ, vé chưa thanh toán, chuyến đã hoàn thành.</summary>
public sealed record VanHanhDto(int DonHuyThangNay, int TongDonThangNay, double TiLeHuy,
                                int DonChoThanhToan, int VeChuaThanhToan,
                                int ChuyenHoanThanh, int ChuyenSapChay);

/// <summary>Một dòng nhật ký quản trị gần đây.</summary>
public sealed record HoatDongDto(string NguoiThucHien, string VaiTro, string HanhDong,
                                 string DoiTuong, string? ChiTiet, DateTime ThoiGian);

public interface IReportService
{
    Task<IReadOnlyList<DoanhThuThangDto>> DoanhThuTheoThangAsync(int nam, CancellationToken ct = default);

    Task<(IReadOnlyList<LapDayDto> ChiTiet, IReadOnlyList<LapDayTuyenDto> TheoTuyen,
          double TiLeTrungBinh)> TiLeLapDayAsync(
        DateOnly tu, DateOnly den, int? maTuyen = null, CancellationToken ct = default);

    Task<KpiDto> KpiAsync(CancellationToken ct = default);

    /// <summary>Top tuyến theo doanh thu thuần trong một tháng.</summary>
    Task<IReadOnlyList<TopTuyenDto>> TopTuyenDoanhThuAsync(int nam, int thang, int top,
                                                           CancellationToken ct = default);

    /// <summary>Top xe theo tỷ lệ lấp đầy trong khoảng ngày.</summary>
    Task<IReadOnlyList<TopXeDto>> TopXeLapDayAsync(DateOnly tu, DateOnly den, int top,
                                                   CancellationToken ct = default);

    /// <summary>Số liệu vận hành cho khối thống kê trên dashboard.</summary>
    Task<VanHanhDto> VanHanhAsync(CancellationToken ct = default);

    /// <summary>Nhật ký thao tác quản trị gần nhất.</summary>
    Task<IReadOnlyList<HoatDongDto>> HoatDongGanDayAsync(int top, CancellationToken ct = default);
}

public sealed class ReportService : IReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<DoanhThuThangDto>> DoanhThuTheoThangAsync(
        int nam, CancellationToken ct = default)
    {
        // Doanh thu gộp: các giao dịch đã thu (1) hoặc đã hoàn (3)
        var thu = await _db.ThanhToans.AsNoTracking()
            .Where(t => (t.TrangThai == 1 || t.TrangThai == 3)
                        && t.ThoiGianTT != null
                        && t.ThoiGianTT.Value.Year == nam)
            .GroupBy(t => t.ThoiGianTT!.Value.Month)
            .Select(g => new
            {
                Thang = g.Key,
                DoanhThu = g.Sum(x => x.SoTien),
                SoDon = g.Select(x => x.MaDatCho).Distinct().Count()
            })
            .ToListAsync(ct);

        // Tiền đã hoàn, trừ theo tháng PHÁT SINH HOÀN (kế toán dồn tích)
        var hoan = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.TrangThai == 3
                        && t.ThoiGianHoan != null
                        && t.ThoiGianHoan.Value.Year == nam)
            .GroupBy(t => t.ThoiGianHoan!.Value.Month)
            .Select(g => new { Thang = g.Key, Hoan = g.Sum(x => x.SoTienHoan ?? 0) })
            .ToListAsync(ct);

        var thuTheoThang = thu.ToDictionary(x => x.Thang);
        var hoanTheoThang = hoan.ToDictionary(x => x.Thang);

        return Enumerable.Range(1, 12)
            .Select(m =>
            {
                thuTheoThang.TryGetValue(m, out var t);
                hoanTheoThang.TryGetValue(m, out var h);

                var daHoan = h?.Hoan ?? 0;
                var gop = t?.DoanhThu ?? 0;

                // Có giao dịch = có dòng ThanhToan trong tháng, kể cả khi thu ròng = 0
                return new DoanhThuThangDto(m, gop - daHoan, t?.SoDon ?? 0, daHoan, t is not null);
            })
            .ToList();
    }

    public async Task<(IReadOnlyList<LapDayDto> ChiTiet, IReadOnlyList<LapDayTuyenDto> TheoTuyen,
                       double TiLeTrungBinh)> TiLeLapDayAsync(
        DateOnly tu, DateOnly den, int? maTuyen = null, CancellationToken ct = default)
    {
        var q = _db.ChuyenXeGhes.AsNoTracking()
            .Where(g => g.Chuyen.NgayDi >= tu
                        && g.Chuyen.NgayDi <= den
                        && g.Chuyen.TrangThai != 0);

        if (maTuyen is not null)
            q = q.Where(g => g.Chuyen.MaTuyen == maTuyen);

        var rows = await q
            .GroupBy(g => new
            {
                g.Chuyen.MaTuyen,
                TenTuyen = g.Chuyen.Tuyen.TenTuyen,
                g.Chuyen.NgayDi
            })
            .Select(x => new
            {
                x.Key.MaTuyen,
                x.Key.TenTuyen,
                x.Key.NgayDi,
                TongGhe = x.Count(),
                GheDaBan = x.Count(g => g.TrangThai == 2)
            })
            .OrderBy(x => x.NgayDi).ThenBy(x => x.TenTuyen)
            .ToListAsync(ct);

        /* Ghế đã bán VÀ đơn đã thanh toán. ChuyenXeGhe không có navigation sang
           DatCho (MaDatChoGiu chỉ là cột rời, không khai báo FK) nên phải join
           tay thay vì đi qua navigation. */
        var daThanhToan = await q
            .Where(g => g.TrangThai == 2 && g.MaDatChoGiu != null)
            .Join(_db.DatChos.AsNoTracking().Where(d => d.TrangThai == 1),
                  g => g.MaDatChoGiu,
                  d => (int?)d.MaDatCho,
                  (g, d) => new { g.Chuyen.MaTuyen, g.Chuyen.NgayDi })
            .GroupBy(x => new { x.MaTuyen, x.NgayDi })
            .Select(x => new { x.Key.MaTuyen, x.Key.NgayDi, So = x.Count() })
            .ToListAsync(ct);

        var daTTTheoNgay = daThanhToan
            .ToDictionary(x => (x.MaTuyen, x.NgayDi), x => x.So);

        var chiTiet = rows.Select(r => new LapDayDto(
            r.MaTuyen, r.TenTuyen, r.NgayDi.ToString("yyyy-MM-dd"),
            r.TongGhe, r.GheDaBan,
            r.TongGhe == 0 ? 0 : Math.Round(r.GheDaBan * 100.0 / r.TongGhe, 2),
            daTTTheoNgay.TryGetValue((r.MaTuyen, r.NgayDi), out var tt) ? tt : 0)).ToList();

        var theoTuyen = rows
            .GroupBy(r => new { r.MaTuyen, r.TenTuyen })
            .Select(g =>
            {
                var tong = g.Sum(x => x.TongGhe);
                var ban = g.Sum(x => x.GheDaBan);
                return new LapDayTuyenDto(g.Key.MaTuyen, g.Key.TenTuyen, tong, ban,
                    tong == 0 ? 0 : Math.Round(ban * 100.0 / tong, 2));
            })
            .OrderByDescending(x => x.TiLe)
            .ToList();

        var tongTatCa = rows.Sum(r => r.TongGhe);
        var trungBinh = tongTatCa == 0
            ? 0
            : Math.Round(rows.Sum(r => r.GheDaBan) * 100.0 / tongTatCa, 2);

        return (chiTiet, theoTuyen, trungBinh);
    }

    public async Task<KpiDto> KpiAsync(CancellationToken ct = default)
    {
        var homNay = DateOnly.FromDateTime(MuiGio.Today);
        var dauThang = new DateTime(MuiGio.Today.Year, MuiGio.Today.Month, 1);

        var thu = await _db.ThanhToans.AsNoTracking()
            .Where(t => (t.TrangThai == 1 || t.TrangThai == 3) && t.ThoiGianTT >= dauThang)
            .SumAsync(t => (decimal?)t.SoTien, ct) ?? 0;

        var hoan = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.TrangThai == 3 && t.ThoiGianHoan >= dauThang)
            .SumAsync(t => (decimal?)t.SoTienHoan, ct) ?? 0;

        var don = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.TrangThai == 1 && d.NgayTao >= dauThang, ct);

        var ve = await _db.Ves.AsNoTracking()
            .CountAsync(v => (v.TrangThai == 1 || v.TrangThai == 2) && v.NgayTao >= dauThang, ct);

        var chuyenSapChay = await _db.ChuyenXes.AsNoTracking()
            .CountAsync(c => c.TrangThai == 1 && c.NgayDi >= homNay, ct);

        var donCho = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.TrangThai == 0, ct);

        var choHoanTay = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.TrangThai == 2 && d.SoTienHoan > 0
                             && d.DsThanhToan.Any(t => t.TrangThai == 1), ct);

        /* Tiền mặt CHƯA thu: không phải doanh thu, nhưng cần nhìn thấy để nhắc
           nhân viên thu và để đối chiếu với báo cáo "Tiền mặt thu tại xe". */
        var donChoThu = await _db.DatChos.AsNoTracking()
            .Where(d => d.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                        && d.TrangThai == TrangThaiDon.ChoThuTaiXe)
            .Select(d => d.TongTien)
            .ToListAsync(ct);

        /* Thẻ KPI lấy 7 NGÀY TỚI, không phải 7 ngày đã qua.
           Trước đây thẻ đo quá khứ (5,39%) trong khi biểu đồ ngay bên dưới vẽ
           7 ngày tới (~18%) — hai con số cạnh nhau mà lệch nhau, người xem tưởng
           một trong hai sai. Với người vận hành, biết chuyến SẮP chạy còn trống
           bao nhiêu cũng hữu ích hơn nhìn lại chuyến đã chạy xong.
           Số quá khứ vẫn giữ, đưa xuống dòng phụ để đối chiếu. */
        var (_, _, tiLe7) = await TiLeLapDayAsync(homNay, homNay.AddDays(7), null, ct);
        var (_, _, tiLeQuaKhu) = await TiLeLapDayAsync(homNay.AddDays(-7), homNay, null, ct);

        /* So sánh với tháng trước. Tháng trước không có doanh thu thì trả null
           thay vì chia cho 0 hoặc báo "+100%" — nhảy từ 0 lên bất kỳ là vô nghĩa
           về mặt phần trăm. */
        /* SO CÙNG KỲ, không so cả tháng: hôm nay mới là ngày 9 nên so 9 ngày của
           tháng này với 31 ngày của tháng trước luôn ra âm nặng và vô nghĩa
           (tháng 12 hiện -69,8% chỉ vì tháng chưa hết). Lấy đúng số ngày đã trôi
           qua của tháng trước để hai bên cùng độ dài. */
        var dauThangTruoc = dauThang.AddMonths(-1);
        var cungKyKetThuc = dauThangTruoc.AddDays(MuiGio.Today.Day);
        var thuTruoc = await _db.ThanhToans.AsNoTracking()
            .Where(t => (t.TrangThai == 1 || t.TrangThai == 3)
                        && t.ThoiGianTT >= dauThangTruoc && t.ThoiGianTT < cungKyKetThuc)
            .SumAsync(t => (decimal?)t.SoTien, ct) ?? 0;
        var hoanTruoc = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.TrangThai == 3
                        && t.ThoiGianHoan >= dauThangTruoc && t.ThoiGianHoan < cungKyKetThuc)
            .SumAsync(t => (decimal?)t.SoTienHoan, ct) ?? 0;
        var doanhThuTruoc = thuTruoc - hoanTruoc;
        var doanhThuNay = thu - hoan;
        var tiLeTang = doanhThuTruoc == 0
            ? (double?)null
            : Math.Round((double)((doanhThuNay - doanhThuTruoc) * 100m / doanhThuTruoc), 1);

        return new KpiDto(doanhThuNay, don, ve, tiLe7, chuyenSapChay, donCho,
            tiLeQuaKhu, choHoanTay, hoan,
            donChoThu.Sum(), donChoThu.Count,
            doanhThuTruoc, tiLeTang);
    }

    public async Task<IReadOnlyList<TopTuyenDto>> TopTuyenDoanhThuAsync(
        int nam, int thang, int top, CancellationToken ct = default)
    {
        var tu = new DateTime(nam, thang, 1);
        var den = tu.AddMonths(1);

        /* Doanh thu quy về tuyến: ThanhToan -> DatCho -> ChuyenXe -> Tuyen.
           Tiền hoàn trừ theo đúng dòng phát sinh hoàn, khớp cách tính của
           DoanhThuTheoThangAsync để hai chỗ không lệch nhau. */
        var rows = await (
                from t in _db.ThanhToans.AsNoTracking()
                where (t.TrangThai == 1 || t.TrangThai == 3)
                      && t.ThoiGianTT >= tu && t.ThoiGianTT < den
                join d in _db.DatChos.AsNoTracking() on t.MaDatCho equals d.MaDatCho
                join c in _db.ChuyenXes.AsNoTracking() on d.MaChuyen equals c.MaChuyen
                join ty in _db.TuyenXes.AsNoTracking() on c.MaTuyen equals ty.MaTuyen
                group new { t, d, c, ty } by new { ty.MaTuyen, ty.TenTuyen }
                into g
                select new
                {
                    g.Key.MaTuyen,
                    g.Key.TenTuyen,
                    DoanhThu = g.Sum(x => x.t.SoTien) - g.Sum(x => x.t.SoTienHoan ?? 0),
                    SoVe = g.Sum(x => (int)x.d.SoLuongVe),
                    SoChuyen = g.Select(x => x.c.MaChuyen).Distinct().Count()
                })
            .OrderByDescending(x => x.DoanhThu)
            .Take(top)
            .ToListAsync(ct);

        return rows.Select(r => new TopTuyenDto(r.MaTuyen, r.TenTuyen, r.DoanhThu,
                                                r.SoVe, r.SoChuyen)).ToList();
    }

    public async Task<IReadOnlyList<TopXeDto>> TopXeLapDayAsync(
        DateOnly tu, DateOnly den, int top, CancellationToken ct = default)
    {
        var rows = await _db.ChuyenXeGhes.AsNoTracking()
            .Where(g => g.Chuyen.NgayDi >= tu && g.Chuyen.NgayDi <= den
                        && g.Chuyen.TrangThai != 0)
            .GroupBy(g => new { g.Chuyen.MaXe, g.Chuyen.Xe.BienSo, g.Chuyen.Xe.LoaiXe })
            .Select(g => new
            {
                g.Key.MaXe,
                g.Key.BienSo,
                g.Key.LoaiXe,
                TongGhe = g.Count(),
                GheDaBan = g.Count(x => x.TrangThai == 2)
            })
            .ToListAsync(ct);

        /* Chỉ xét xe có ít nhất 20 ghế trong khoảng: một chuyến lẻ 2/2 ghế sẽ
           cho 100% và chiếm suất top, trong khi không nói lên điều gì. */
        return rows
            .Where(r => r.TongGhe >= 20)
            .Select(r => new TopXeDto(r.MaXe, r.BienSo, r.LoaiXe, r.TongGhe, r.GheDaBan,
                                      Math.Round(r.GheDaBan * 100.0 / r.TongGhe, 1)))
            .OrderByDescending(r => r.TiLe)
            .ThenByDescending(r => r.GheDaBan)
            .Take(top)
            .ToList();
    }

    public async Task<VanHanhDto> VanHanhAsync(CancellationToken ct = default)
    {
        var homNay = DateOnly.FromDateTime(MuiGio.Today);
        var dauThang = new DateTime(MuiGio.Today.Year, MuiGio.Today.Month, 1);

        var tongDonThang = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.NgayTao >= dauThang, ct);

        var donHuyThang = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.NgayTao >= dauThang
                             && (d.TrangThai == TrangThaiDon.DaHuy
                                 || d.TrangThai == TrangThaiDon.HetHan), ct);

        var donCho = await _db.DatChos.AsNoTracking()
            .Where(d => d.TrangThai == TrangThaiDon.ChoThanhToan)
            .Select(d => (int)d.SoLuongVe)
            .ToListAsync(ct);

        var chuyenHoanThanh = await _db.ChuyenXes.AsNoTracking()
            .CountAsync(c => c.TrangThai != 0 && c.NgayDi < homNay, ct);

        var chuyenSapChay = await _db.ChuyenXes.AsNoTracking()
            .CountAsync(c => c.TrangThai == 1 && c.NgayDi >= homNay, ct);

        return new VanHanhDto(donHuyThang, tongDonThang,
                              tongDonThang == 0 ? 0 : Math.Round(donHuyThang * 100.0 / tongDonThang, 1),
                              donCho.Count, donCho.Sum(), chuyenHoanThanh, chuyenSapChay);
    }

    public async Task<IReadOnlyList<HoatDongDto>> HoatDongGanDayAsync(
        int top, CancellationToken ct = default)
        => await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.ThoiGian)
            .Take(top)
            .Select(a => new HoatDongDto(a.NguoiThucHien, a.VaiTro, a.HanhDong,
                                         a.DoiTuong, a.ChiTiet, a.ThoiGian))
            .ToListAsync(ct);
}

using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

public sealed record NhaXeDto(
    int MaNhaXe, string MaCode, string TenNhaXe, string MauLogo,
    string? AnhUrl, decimal DiemDanhGia, int SoDanhGia)
{
    /// <summary>2 chữ cái đầu của mã, dùng vẽ logo monogram bằng CSS.</summary>
    public string ChuVietTat => MaCode.Length >= 2
        ? MaCode[..2].ToUpperInvariant()
        : MaCode.ToUpperInvariant();
}

public sealed record ChuyenXeDto(
    int MaChuyen,
    string TenTuyen,
    string DiemDi,
    string DiemDen,
    DateOnly NgayDi,
    TimeOnly GioKhoiHanh,
    TimeOnly? GioDen,
    int ThoiGianPhut,
    string LoaiXe,
    string BienSo,
    decimal GiaVeThapNhat,
    int TongGhe,
    int GheTrong,
    NhaXeDto? NhaXe,
    /* Mã tuyến (vd "SGN-DLT") để tra màu tuyến ở TuyenAnh — thêm ở cuối và có
       mặc định để không phá các chỗ khởi tạo theo vị trí khác. */
    string? MaCodeTuyen = null);

public sealed record TuyenNoiBatDto(
    int MaTuyen, string MaCode, string TenTuyen, string DiemDi, string DiemDen,
    int MaBenDi, int MaBenDen, int? ThoiGianPhut, decimal GiaTu, int SoChuyen,
    string? LoaiXePhoBien = null, string? TenNhaXeNoiBat = null, decimal? DiemDanhGia = null);

/// <summary>Bến xe nổi bật: dùng cho mục "Bến xe khách" ở trang chủ.</summary>
public sealed record BenXeNoiBatDto(
    int MaBen, string MaCode, string TenBen, string TinhThanh, string? DiaChi,
    int SoTuyen, int SoChuyen);

/// <summary>Bến đến có tuyến khởi hành từ một bến đi (dùng khi chọn bến ở trang chủ).</summary>
public sealed record BenXeDenDto(
    int MaBen, string TenBen, string TinhThanh, int SoTuyen, int SoChuyen);

/// <summary>Tiêu chí tìm kiếm + sắp xếp + lọc, đến từ query string.</summary>
public sealed record TieuChiTimKiem(
    int MaBenDi,
    int MaBenDen,
    DateOnly NgayDi,
    string SapXep = "mac-dinh",
    IReadOnlyList<int>? MaNhaXes = null,
    string? GioDi = null,          // sang | chieu | toi
    decimal? GiaMin = null,
    decimal? GiaMax = null,
    decimal? DanhGiaMin = null);

public sealed record KetQuaTimKiemVm(
    IReadOnlyList<ChuyenXeDto> KetQua,
    IReadOnlyList<NhaXeDto> DanhSachNhaXe,
    int TongTruocLoc,
    int SoSang, int SoChieu, int SoToi,
    decimal GiaThapNhat, decimal GiaCaoNhat)
{
    public bool CoLoc => KetQua.Count != TongTruocLoc;
}

public interface IChuyenXeService
{
    Task<IReadOnlyList<BenXeDto>> LayDanhSachBenAsync(CancellationToken ct = default);
    Task<KetQuaTimKiemVm> TimChuyenAsync(TieuChiTimKiem tieuChi, CancellationToken ct = default);
    Task<SoDoGheVm?> LaySoDoGheAsync(int maChuyen, CancellationToken ct = default);
    Task<IReadOnlyList<TuyenNoiBatDto>> TuyenNoiBatAsync(int top = 6, CancellationToken ct = default);
    Task<IReadOnlyList<NhaXeDto>> NhaXeNoiBatAsync(int top = 8, CancellationToken ct = default);
    Task<IReadOnlyList<BenXeNoiBatDto>> BenXeNoiBatAsync(int top = 8, CancellationToken ct = default);
    Task<IReadOnlyList<BenXeDenDto>> BenXeDenTuAsync(int maBenDi, CancellationToken ct = default);
}

public sealed class ChuyenXeService : IChuyenXeService
{
    private readonly AppDbContext _db;

    public ChuyenXeService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<BenXeDto>> LayDanhSachBenAsync(CancellationToken ct = default)
        => await _db.BenXes.AsNoTracking()
            .Where(b => b.TrangThai == 1)
            .OrderBy(b => b.TenBen)
            .Select(b => new BenXeDto(b.MaBen, b.TenBen, b.TinhThanh))
            .ToListAsync(ct);

    /* =========================================================================
       TÌM CHUYẾN
       Lọc/sắp xếp làm ở bộ nhớ vì phạm vi dữ liệu chỉ là MỘT tuyến trong MỘT ngày
       (vài chục chuyến) — đổi lại sidebar có ngay số lượng theo từng nhóm lọc.
       Nếu mở rộng ra nhiều tuyến/ngày thì phải đẩy Where/OrderBy xuống SQL.
       ========================================================================= */
    public async Task<KetQuaTimKiemVm> TimChuyenAsync(TieuChiTimKiem tc,
                                                      CancellationToken ct = default)
    {
        // Chụp biến ngoài trước khi vào LINQ - tránh GETDATE() bị gọi nhiều lần
        var now = MuiGio.Now;

        var rows = await _db.ChuyenXes.AsNoTracking()
            .Where(c => c.NgayDi == tc.NgayDi
                        && c.TrangThai == 1
                        && c.Tuyen.MaBenDi == tc.MaBenDi
                        && c.Tuyen.MaBenDen == tc.MaBenDen)
            .Where(c => c.NgayDi > DateOnly.FromDateTime(now)
                        || c.GioKhoiHanh > TimeOnly.FromDateTime(now))
            .Select(c => new
            {
                c.MaChuyen,
                TenTuyen = c.Tuyen.TenTuyen,
                MaCodeTuyen = c.Tuyen.MaCode,
                DiemDi = c.Tuyen.BenDi.TenBen,
                DiemDen = c.Tuyen.BenDen.TenBen,
                c.NgayDi,
                c.GioKhoiHanh,
                c.GioDenDuKien,
                c.Tuyen.ThoiGianPhut,
                c.Xe.LoaiXe,
                c.Xe.BienSo,
                GiaThapNhat = c.DsGhe.Min(g => (decimal?)g.GiaVe) ?? c.GiaVeCoBan,
                TongGhe = c.DsGhe.Count(),
                GheTrong = c.DsGhe.Count(g => g.TrangThai == 0
                                              || (g.TrangThai == 1 && g.HetHanGiu < now)),
                NhaXeId = c.Xe.MaNhaXe,
                NhaXeCode = c.Xe.NhaXe != null ? c.Xe.NhaXe.MaCode : null,
                TenNhaXe = c.Xe.NhaXe != null ? c.Xe.NhaXe.TenNhaXe : null,
                MauLogo = c.Xe.NhaXe != null ? c.Xe.NhaXe.MauLogo : null,
                AnhNhaXe = c.Xe.NhaXe != null ? c.Xe.NhaXe.AnhUrl : null,
                Diem = c.Xe.NhaXe != null ? c.Xe.NhaXe.DiemDanhGia : 0m,
                SoDanhGia = c.Xe.NhaXe != null ? c.Xe.NhaXe.SoDanhGia : 0
            })
            .OrderBy(c => c.GioKhoiHanh)
            .ToListAsync(ct);

        var tatCa = rows.Select(r => new ChuyenXeDto(
            r.MaChuyen, r.TenTuyen, r.DiemDi, r.DiemDen, r.NgayDi,
            r.GioKhoiHanh,
            r.GioDenDuKien is null ? null : TimeOnly.FromDateTime(r.GioDenDuKien.Value),
            r.ThoiGianPhut ?? 0,
            r.LoaiXe, r.BienSo, r.GiaThapNhat, r.TongGhe, r.GheTrong,
            r.NhaXeId is null || r.NhaXeCode is null
                ? null
                : new NhaXeDto(r.NhaXeId.Value, r.NhaXeCode, r.TenNhaXe!,
                               r.MauLogo ?? "#0f2c4d", r.AnhNhaXe, r.Diem, r.SoDanhGia),
            r.MaCodeTuyen))
            .ToList();

        /* ---------- Lọc ---------- */
        IEnumerable<ChuyenXeDto> ds = tatCa;

        if (tc.MaNhaXes is { Count: > 0 })
            ds = ds.Where(x => x.NhaXe is not null && tc.MaNhaXes.Contains(x.NhaXe.MaNhaXe));

        if (!string.IsNullOrEmpty(tc.GioDi))
            ds = ds.Where(x => KhopGio(x.GioKhoiHanh, tc.GioDi));

        if (tc.GiaMin is not null) ds = ds.Where(x => x.GiaVeThapNhat >= tc.GiaMin);
        if (tc.GiaMax is not null) ds = ds.Where(x => x.GiaVeThapNhat <= tc.GiaMax);
        if (tc.DanhGiaMin is not null)
            ds = ds.Where(x => x.NhaXe is not null && x.NhaXe.DiemDanhGia >= tc.DanhGiaMin);

        /* ---------- Sắp xếp ---------- */
        ds = tc.SapXep switch
        {
            "som-nhat" => ds.OrderBy(x => x.GioKhoiHanh),
            "muon-nhat" => ds.OrderByDescending(x => x.GioKhoiHanh),
            "gia-tang" => ds.OrderBy(x => x.GiaVeThapNhat),
            "gia-giam" => ds.OrderByDescending(x => x.GiaVeThapNhat),
            "danh-gia" => ds.OrderByDescending(x => x.NhaXe?.DiemDanhGia ?? 0),
            _ => ds.OrderBy(x => x.GioKhoiHanh)
        };

        var danhSachNhaXe = tatCa
            .Where(x => x.NhaXe is not null)
            .Select(x => x.NhaXe!)
            .DistinctBy(x => x.MaNhaXe)
            .OrderByDescending(x => x.DiemDanhGia)
            .ToList();

        return new KetQuaTimKiemVm(
            ds.ToList(),
            danhSachNhaXe,
            tatCa.Count,
            tatCa.Count(x => KhopGio(x.GioKhoiHanh, "sang")),
            tatCa.Count(x => KhopGio(x.GioKhoiHanh, "chieu")),
            tatCa.Count(x => KhopGio(x.GioKhoiHanh, "toi")),
            tatCa.Count == 0 ? 0 : tatCa.Min(x => x.GiaVeThapNhat),
            tatCa.Count == 0 ? 0 : tatCa.Max(x => x.GiaVeThapNhat));
    }

    private static bool KhopGio(TimeOnly gio, string nhom) => nhom switch
    {
        "sang" => gio.Hour < 12,
        "chieu" => gio.Hour is >= 12 and < 18,
        "toi" => gio.Hour >= 18,
        _ => true
    };

    public async Task<SoDoGheVm?> LaySoDoGheAsync(int maChuyen, CancellationToken ct = default)
    {
        var now = MuiGio.Now;

        var chuyen = await _db.ChuyenXes.AsNoTracking()
            .Where(c => c.MaChuyen == maChuyen)
            .Select(c => new
            {
                c.MaChuyen,
                TenTuyen = c.Tuyen.TenTuyen,
                DiemDi = c.Tuyen.BenDi.TenBen,
                DiemDen = c.Tuyen.BenDen.TenBen,
                c.NgayDi,
                c.GioKhoiHanh,
                c.GiaVeCoBan,
                c.Xe.LoaiXe,
                c.Xe.BienSo
            })
            .FirstOrDefaultAsync(ct);

        if (chuyen is null) return null;

        var ghe = await _db.ChuyenXeGhes.AsNoTracking()
            .Where(g => g.MaChuyen == maChuyen)
            .OrderBy(g => g.Ghe.Tang).ThenBy(g => g.Ghe.ViTri)
            .Select(g => new
            {
                g.MaGhe, g.Ghe.SoGhe, g.Ghe.Tang, g.Ghe.ViTri,
                g.Ghe.LoaiGhe, g.GiaVe, g.TrangThai, g.HetHanGiu
            })
            .ToListAsync(ct);

        var danhSach = ghe.Select(g => new GheDto(
                g.MaGhe, g.SoGhe, g.Tang, g.ViTri, g.LoaiGhe, g.GiaVe,
                // Ghế đang giữ nhưng quá hạn -> coi như trống
                g.TrangThai == 1 && g.HetHanGiu < now ? (byte)0 : g.TrangThai))
            .ToList();

        return new SoDoGheVm(chuyen.MaChuyen, chuyen.TenTuyen, chuyen.DiemDi, chuyen.DiemDen,
            chuyen.NgayDi, chuyen.GioKhoiHanh, chuyen.LoaiXe, chuyen.BienSo,
            chuyen.GiaVeCoBan, danhSach);
    }

    public async Task<IReadOnlyList<TuyenNoiBatDto>> TuyenNoiBatAsync(
        int top = 6, CancellationToken ct = default)
    {
        var homNay = DateOnly.FromDateTime(MuiGio.Today);

        var chuyen = await _db.ChuyenXes.AsNoTracking()
            .Where(c => c.TrangThai == 1 && c.NgayDi >= homNay)
            .Select(c => new
            {
                c.MaTuyen,
                c.Tuyen.MaCode,
                c.Tuyen.TenTuyen,
                DiemDi = c.Tuyen.BenDi.TenBen,
                DiemDen = c.Tuyen.BenDen.TenBen,
                c.Tuyen.MaBenDi,
                c.Tuyen.MaBenDen,
                c.Tuyen.ThoiGianPhut,
                c.GiaVeCoBan,
                c.Xe.LoaiXe,
                TenNhaXe = c.Xe.NhaXe != null ? c.Xe.NhaXe.TenNhaXe : null,
                Diem = c.Xe.NhaXe != null ? c.Xe.NhaXe.DiemDanhGia : 0m
            })
            .ToListAsync(ct);

        var dsTuyen = chuyen
            .GroupBy(c => new
            {
                c.MaTuyen, c.MaCode, c.TenTuyen, c.DiemDi, c.DiemDen,
                c.MaBenDi, c.MaBenDen, c.ThoiGianPhut
            })
            .Select(g =>
            {
                var loaiXe = g.GroupBy(x => x.LoaiXe)
                    .OrderByDescending(x => x.Count())
                    .First().Key;
                var nhaXe = g.Where(x => x.TenNhaXe != null)
                    .GroupBy(x => x.TenNhaXe)
                    .OrderByDescending(x => x.Count())
                    .FirstOrDefault();
                return new TuyenNoiBatDto(
                    g.Key.MaTuyen, g.Key.MaCode, g.Key.TenTuyen, g.Key.DiemDi, g.Key.DiemDen,
                    g.Key.MaBenDi, g.Key.MaBenDen, g.Key.ThoiGianPhut,
                    g.Min(x => x.GiaVeCoBan), g.Count(),
                    loaiXe, nhaXe?.Key, nhaXe?.First().Diem);
            })
            .OrderByDescending(x => x.SoChuyen)
            .Take(top)
            .ToList();

        return dsTuyen;
    }

    public async Task<IReadOnlyList<NhaXeDto>> NhaXeNoiBatAsync(int top = 8,
                                                              CancellationToken ct = default)
        => await _db.NhaXes.AsNoTracking()
            .Where(n => n.TrangThai == 1)
            .OrderByDescending(n => n.DiemDanhGia)
            .ThenByDescending(n => n.SoDanhGia)
            .Take(top)
            .Select(n => new NhaXeDto(n.MaNhaXe, n.MaCode, n.TenNhaXe, n.MauLogo,
                                       n.AnhUrl, n.DiemDanhGia, n.SoDanhGia))
            .ToListAsync(ct);

    /// <summary>
    /// Bến xe nổi bật, xếp theo số chuyến sắp chạy (từ hôm nay trở đi).
    /// Bến là đầu tuyến HOẶC cuối tuyến đều tính — người dùng hay tìm chuyến
    /// từ bến về bến chứ không phân biệt chiều.
    /// </summary>
    public async Task<IReadOnlyList<BenXeNoiBatDto>> BenXeNoiBatAsync(int top = 8,
                                                                      CancellationToken ct = default)
    {
        var homNay = DateOnly.FromDateTime(MuiGio.Today);

        var ben = await _db.BenXes.AsNoTracking()
            .Where(b => b.TrangThai == 1)
            .Select(b => new
            {
                b.MaBen,
                b.MaCode,
                b.TenBen,
                b.TinhThanh,
                b.DiaChi,
                SoTuyen = _db.TuyenXes.Count(t => t.TrangThai == 1
                                                  && (t.MaBenDi == b.MaBen || t.MaBenDen == b.MaBen)),
                SoChuyen = _db.ChuyenXes.Count(c => c.TrangThai == 1
                                                    && c.NgayDi >= homNay
                                                    && (c.Tuyen.MaBenDi == b.MaBen
                                                        || c.Tuyen.MaBenDen == b.MaBen))
            })
            .OrderByDescending(b => b.SoChuyen)
            .ThenByDescending(b => b.SoTuyen)
            .Take(top)
            .ToListAsync(ct);

        return ben.Select(b => new BenXeNoiBatDto(
            b.MaBen, b.MaCode, b.TenBen, b.TinhThanh, b.DiaChi, b.SoTuyen, b.SoChuyen))
            .ToList();
    }

    /// <summary>
    /// Các bến đến có tuyến khởi hành từ bến đi, xếp theo số chuyến sắp chạy.
    /// Dùng để gợi ý nơi đến khi người dùng bấm vào một bến xe ở trang chủ.
    /// </summary>
    public async Task<IReadOnlyList<BenXeDenDto>> BenXeDenTuAsync(int maBenDi,
                                                                  CancellationToken ct = default)
    {
        var homNay = DateOnly.FromDateTime(MuiGio.Today);

        var ds = await _db.TuyenXes.AsNoTracking()
            .Where(t => t.TrangThai == 1 && t.MaBenDi == maBenDi)
            .Select(t => new
            {
                t.MaBenDen,
                TenBen = t.BenDen.TenBen,
                TinhThanh = t.BenDen.TinhThanh,
                SoChuyen = _db.ChuyenXes.Count(c => c.TrangThai == 1
                                                    && c.MaTuyen == t.MaTuyen
                                                    && c.NgayDi >= homNay)
            })
            .ToListAsync(ct);

        return ds
            .GroupBy(x => new { x.MaBenDen, x.TenBen, x.TinhThanh })
            .Select(g => new BenXeDenDto(g.Key.MaBenDen, g.Key.TenBen, g.Key.TinhThanh,
                                         g.Count(), g.Sum(x => x.SoChuyen)))
            .OrderByDescending(x => x.SoChuyen)
            .ThenBy(x => x.TenBen)
            .ToList();
    }
}

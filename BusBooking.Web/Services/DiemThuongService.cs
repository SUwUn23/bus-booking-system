using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

public sealed record KetQuaMaGiamGia(
    bool Ok, string ThongBao, decimal SoTienGiam = 0, decimal TongSauGiam = 0,
    int? MaGiamGia = null, string? MaCode = null);

public sealed record KetQuaDoiDiem(
    bool Ok, string ThongBao, string? MaCode = null, int DiemConLai = 0);

public interface IDiemThuongService
{
    Task<IReadOnlyList<PhieuGiamGia>> MaKhaDungAsync(int maKhachHang, CancellationToken ct = default);
    Task<IReadOnlyList<PhieuGiamGia>> MaDoiDiemAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DiemThuong>> LichSuAsync(int maKhachHang, CancellationToken ct = default);

    Task<KetQuaMaGiamGia> KiemTraAsync(string maCode, int maKhachHang, decimal tongTien,
        int? boQuaMaDatCho = null, CancellationToken ct = default);

    Task<KetQuaMaGiamGia> ApDungAsync(int maDatCho, string maCode, int maKhachHang,
        CancellationToken ct = default);

    Task<KetQuaMaGiamGia> BoMaAsync(int maDatCho, int maKhachHang,
        CancellationToken ct = default);

    Task<KetQuaDoiDiem> DoiDiemAsync(int maKhachHang, int maGiamGiaId,
        CancellationToken ct = default);

    /// <summary>Cộng 10 điểm khi chuyến đã hoàn thành (soát vé). Trả về số điểm đã cộng.</summary>
    Task<int> CongDiemChuyenAsync(int maDatCho, CancellationToken ct = default);
}

public sealed class DiemThuongService : IDiemThuongService
{
    private const int DiemMoiChuyen = 10;

    private readonly AppDbContext _db;

    public DiemThuongService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<PhieuGiamGia>> MaKhaDungAsync(int maKhachHang,
                                                                  CancellationToken ct = default)
    {
        var now = MuiGio.Now;

        var ds = await _db.MaGiamGias.AsNoTracking()
            .Where(m => m.TrangThai == 1
                        && m.DiemDoi == 0
                        && (m.MaKhachHang == null || m.MaKhachHang == maKhachHang)
                        && (m.NgayBatDau == null || m.NgayBatDau <= now)
                        && (m.NgayKetThuc == null || m.NgayKetThuc >= now))
            .OrderBy(m => m.MaGiamGia)
            .ToListAsync(ct);

        var ids = ds.Select(m => m.MaGiamGia).ToList();

        var usage = await _db.DatChos.AsNoTracking()
            .Where(d => d.MaGiamGia != null
                        && (d.TrangThai == 0 || d.TrangThai == 1)
                        && ids.Contains(d.MaGiamGia.Value))
            .GroupBy(d => d.MaGiamGia!.Value)
            .Select(g => new
            {
                Id = g.Key,
                Tong = g.Count(),
                CuaToi = g.Count(x => x.MaKhachHang == maKhachHang)
            })
            .ToListAsync(ct);

        var map = usage.ToDictionary(x => x.Id);

        return ds.Where(m =>
        {
            var u = map.GetValueOrDefault(m.MaGiamGia);
            var tong = u?.Tong ?? 0;
            var cuaToi = u?.CuaToi ?? 0;

            return (m.SoLuong == null || tong < m.SoLuong) && cuaToi < m.MoiKhach;
        }).ToList();
    }

    public async Task<IReadOnlyList<PhieuGiamGia>> MaDoiDiemAsync(CancellationToken ct = default)
    {
        var now = MuiGio.Now;

        return await _db.MaGiamGias.AsNoTracking()
            .Where(m => m.TrangThai == 1
                        && m.DiemDoi > 0
                        && m.MaKhachHang == null
                        && (m.NgayBatDau == null || m.NgayBatDau <= now)
                        && (m.NgayKetThuc == null || m.NgayKetThuc >= now))
            .OrderBy(m => m.DiemDoi)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DiemThuong>> LichSuAsync(int maKhachHang,
                                                              CancellationToken ct = default)
        => await _db.DiemThuongs.AsNoTracking()
            .Where(x => x.MaKhachHang == maKhachHang)
            .OrderByDescending(x => x.NgayTao).ThenByDescending(x => x.MaDiem)
            .Take(100)
            .ToListAsync(ct);

    public async Task<KetQuaMaGiamGia> KiemTraAsync(string maCode, int maKhachHang,
        decimal tongTien, int? boQuaMaDatCho = null, CancellationToken ct = default)
    {
        var code = (maCode ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
            return new(false, "Vui lòng nhập mã giảm giá.");

        var now = MuiGio.Now;

        var m = await _db.MaGiamGias.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaCode == code && x.TrangThai == 1, ct);

        if (m is null)
            return new(false, "Mã giảm giá không tồn tại.");

        if (m.MaKhachHang is not null && m.MaKhachHang != maKhachHang)
            return new(false, "Mã này không dành cho tài khoản của bạn.");

        if (m.DiemDoi > 0)
            return new(false, "Mã này cần đổi bằng điểm trong mục Điểm thưởng.");

        if (m.NgayBatDau is { } bd && bd > now)
            return new(false, "Mã chưa đến thời gian sử dụng.");

        if (m.NgayKetThuc is { } kt && kt < now)
            return new(false, "Mã đã hết hạn.");

        if (tongTien < m.DonToiThieu)
            return new(false, $"Đơn tối thiểu {m.DonToiThieu:N0}đ để dùng mã này.");

        var usage = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.MaGiamGia == m.MaGiamGia
                             && (d.TrangThai == 0 || d.TrangThai == 1)
                             && (boQuaMaDatCho == null || d.MaDatCho != boQuaMaDatCho), ct);

        if (m.SoLuong is { } sl && usage >= sl)
            return new(false, "Mã đã hết lượt sử dụng.");

        var cuaToi = await _db.DatChos.AsNoTracking()
            .CountAsync(d => d.MaGiamGia == m.MaGiamGia
                             && d.MaKhachHang == maKhachHang
                             && (d.TrangThai == 0 || d.TrangThai == 1)
                             && (boQuaMaDatCho == null || d.MaDatCho != boQuaMaDatCho), ct);

        if (cuaToi >= m.MoiKhach)
            return new(false, "Bạn đã dùng mã này rồi.");

        decimal giam;

        if (m.Loai == 1)
        {
            giam = tongTien * m.GiaTri / 100m;
            if (m.GiaTriToiDa is { } max && giam > max) giam = max;
        }
        else
        {
            giam = m.GiaTri;
        }

        giam = Math.Min(giam, tongTien);
        giam = Math.Floor(giam / 1000m) * 1000m;   // làm tròn xuống 1.000đ

        if (giam <= 0)
            return new(false, "Mã không áp dụng được cho đơn này.");

        return new(true, $"Đã áp dụng mã {m.MaCode}, giảm {giam:N0}đ.",
            giam, tongTien - giam, m.MaGiamGia, m.MaCode);
    }

    public async Task<KetQuaMaGiamGia> ApDungAsync(int maDatCho, string maCode,
        int maKhachHang, CancellationToken ct = default)
    {
        var don = await _db.DatChos
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang, ct);

        if (don is null)
            return new(false, "Không tìm thấy đơn hàng của bạn.");

        if (don.TrangThai != 0)
            return new(false, "Đơn đã thanh toán hoặc đã hủy.");

        if (don.HetHanThanhToan is { } hetHan && hetHan < MuiGio.Now)
            return new(false, "Đơn đã hết hạn giữ chỗ.");

        // Khôi phục giá gốc trước khi kiểm tra mã mới
        var gross = don.TongTien + don.SoTienGiam;

        var kq = await KiemTraAsync(maCode, maKhachHang, gross, maDatCho, ct);
        if (!kq.Ok) return kq;

        var maMoi = kq.MaGiamGia!.Value;

        if (don.MaGiamGia != maMoi)
        {
            /* Giữ 1 lượt cho mã mới bằng UPDATE nguyên tử: hai request đồng thời
               không thể cùng vượt SoLuong. */
            var giuLuot = await _db.MaGiamGias
                .Where(m => m.MaGiamGia == maMoi
                            && (m.SoLuong == null || m.DaDung < m.SoLuong))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.DaDung, m => m.DaDung + 1), ct);

            if (giuLuot == 0)
                return new(false, "Mã đã hết lượt sử dụng.");

            // Trả lại lượt cho mã cũ (nếu đang dùng mã khác)
            if (don.MaGiamGia is { } maCu)
            {
                await _db.MaGiamGias
                    .Where(m => m.MaGiamGia == maCu && m.DaDung > 0)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.DaDung, m => m.DaDung - 1), ct);
            }
        }

        don.MaGiamGia = maMoi;
        don.SoTienGiam = kq.SoTienGiam;
        don.TongTien = gross - kq.SoTienGiam;
        don.NgayCapNhat = MuiGio.Now;

        await _db.SaveChangesAsync(ct);
        await HuyThanhToanChoAsync(maDatCho, ct);

        return kq;
    }

    public async Task<KetQuaMaGiamGia> BoMaAsync(int maDatCho, int maKhachHang,
                                                  CancellationToken ct = default)
    {
        var don = await _db.DatChos
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang, ct);

        if (don is null)
            return new(false, "Không tìm thấy đơn hàng của bạn.");

        if (don.TrangThai != 0)
            return new(false, "Đơn đã thanh toán hoặc đã hủy.");

        var gross = don.TongTien + don.SoTienGiam;

        if (don.MaGiamGia is { } maCu)
        {
            await _db.MaGiamGias
                .Where(m => m.MaGiamGia == maCu && m.DaDung > 0)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.DaDung, m => m.DaDung - 1), ct);
        }

        don.MaGiamGia = null;
        don.SoTienGiam = 0;
        don.TongTien = gross;
        don.NgayCapNhat = MuiGio.Now;

        await _db.SaveChangesAsync(ct);
        await HuyThanhToanChoAsync(maDatCho, ct);

        return new(true, "Đã bỏ mã giảm giá.", 0, gross);
    }

    /// <summary>Hủy các link thanh toán còn treo khi giá đơn thay đổi.</summary>
    private async Task HuyThanhToanChoAsync(int maDatCho, CancellationToken ct)
    {
        await _db.ThanhToans
            .Where(t => t.MaDatCho == maDatCho && t.TrangThai == 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.TrangThai, (byte)2)
                .SetProperty(t => t.ThongDiep, "Hủy do thay đổi mã giảm giá"), ct);
    }

    public async Task<KetQuaDoiDiem> DoiDiemAsync(int maKhachHang, int maGiamGiaId,
                                                   CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            try
            {
                var khach = await _db.KhachHangs
                    .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);

                if (khach is null)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDoiDiem(false, "Không tìm thấy tài khoản.");
                }

                var now = MuiGio.Now;

                var mau = await _db.MaGiamGias.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.MaGiamGia == maGiamGiaId
                                              && x.TrangThai == 1
                                              && x.DiemDoi > 0
                                              && x.MaKhachHang == null, ct);

                if (mau is null)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDoiDiem(false, "Chương trình đổi điểm không tồn tại.");
                }

                /* Trừ điểm bằng UPDATE có điều kiện: hai request song song cùng
                   đọc "đủ điểm" cũng chỉ một request trừ được (rows = 1). */
                var rows = await _db.KhachHangs
                    .Where(x => x.MaKhachHang == maKhachHang
                                && x.DiemTichLuy >= mau.DiemDoi)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        x => x.DiemTichLuy, x => x.DiemTichLuy - mau.DiemDoi), ct);

                if (rows == 0)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDoiDiem(false,
                        $"Bạn cần {mau.DiemDoi} điểm để đổi mã này.");
                }

                var code = ($"{mau.MaCode}-{Guid.NewGuid():N}")[..20].ToUpperInvariant();

                var ca = new PhieuGiamGia
                {
                    MaCode = code,
                    Ten = mau.Ten,
                    MoTa = mau.MoTa,
                    Loai = mau.Loai,
                    GiaTri = mau.GiaTri,
                    GiaTriToiDa = mau.GiaTriToiDa,
                    DonToiThieu = mau.DonToiThieu,
                    NgayBatDau = now,
                    NgayKetThuc = now.AddDays(30),
                    SoLuong = 1,
                    DaDung = 0,
                    MoiKhach = 1,
                    DiemDoi = 0,
                    MaKhachHang = maKhachHang,
                    TrangThai = 1,
                    NgayTao = now
                };

                _db.MaGiamGias.Add(ca);

                _db.DiemThuongs.Add(new DiemThuong
                {
                    MaKhachHang = maKhachHang,
                    MaGiamGiaNavigation = ca,
                    SoDiem = -mau.DiemDoi,
                    Loai = 2,
                    MoTa = $"Đổi {mau.DiemDoi} điểm lấy mã {mau.Ten}",
                    NgayTao = now
                });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                var conLai = await _db.KhachHangs.AsNoTracking()
                    .Where(x => x.MaKhachHang == maKhachHang)
                    .Select(x => x.DiemTichLuy)
                    .FirstAsync(ct);

                return new KetQuaDoiDiem(true,
                    $"Đã đổi {mau.DiemDoi} điểm. Mã của bạn: {code}",
                    code, conLai);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    public async Task<int> CongDiemChuyenAsync(int maDatCho, CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null || don.TrangThai != 1)
            return 0;

        var daCong = await _db.DiemThuongs.AsNoTracking()
            .AnyAsync(x => x.MaDatCho == maDatCho && x.Loai == 1, ct);

        if (daCong) return 0;

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            try
            {
                _db.DiemThuongs.Add(new DiemThuong
                {
                    MaKhachHang = don.MaKhachHang,
                    MaDatCho = maDatCho,
                    SoDiem = DiemMoiChuyen,
                    Loai = 1,
                    MoTa = $"Hoàn thành chuyến {don.MaCode}",
                    NgayTao = MuiGio.Now
                });

                await _db.SaveChangesAsync(ct);

                await _db.KhachHangs
                    .Where(x => x.MaKhachHang == don.MaKhachHang)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        x => x.DiemTichLuy, x => x.DiemTichLuy + DiemMoiChuyen), ct);

                await tx.CommitAsync(ct);
                return DiemMoiChuyen;
            }
            catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
            {
                // Vé thứ 2 của cùng đơn được soát -> đã cộng điểm rồi
                await tx.RollbackAsync(ct);
                return 0;
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    /* ---------------- Hiển thị ---------------- */

    public static string MoTaGiaTri(PhieuGiamGia m)
    {
        if (m.Loai == 1)
        {
            var s = $"Giảm {m.GiaTri:0.##}%";
            if (m.GiaTriToiDa is { } max) s += $" · tối đa {max:N0}đ";
            return s;
        }

        return $"Giảm {m.GiaTri:N0}đ";
    }

    public static string HanDung(PhieuGiamGia m)
        => m.NgayKetThuc is { } kt ? $"HSD {kt:dd/MM/yyyy}" : "Không giới hạn";

    private static bool LaLoiTrungKhoa(DbUpdateException ex)
        => ex.InnerException is SqlException sql && sql.Number is 2601 or 2627;
}

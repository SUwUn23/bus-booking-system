using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/// <summary>Kết quả đăng nhập của nhân viên soát vé.</summary>
public sealed record KetQuaNhanVien(bool Ok, string? Loi, NhanVien? NhanVien);

public interface INhanVienService
{
    /// <summary>
    /// Đăng nhập nhân viên soát vé. Cùng cơ chế với tài khoản khách:
    /// khóa tạm 15 phút sau 5 lần sai, không tiết lộ tài khoản có tồn tại hay không.
    /// </summary>
    Task<KetQuaNhanVien> DangNhapAsync(string tenDangNhap, string matKhau,
                                       CancellationToken ct = default);

    Task<IReadOnlyList<NhanVien>> DanhSachAsync(CancellationToken ct = default);

    Task<(bool Ok, string? Loi)> TaoAsync(string tenDangNhap, string hoTen, string? soDienThoai,
                                          string matKhau, CancellationToken ct = default);

    Task<(bool Ok, string? Loi)> DatLaiMatKhauAsync(int maNhanVien, string matKhau,
                                                    CancellationToken ct = default);

    Task<(bool Ok, string? Loi)> DoiTrangThaiAsync(int maNhanVien, CancellationToken ct = default);

    /// <summary>Dùng cho bước kiểm tra lại cookie: tài khoản còn hoạt động không.</summary>
    Task<bool> ConHoatDongAsync(int maNhanVien, CancellationToken ct = default);
}

public sealed class NhanVienService : INhanVienService
{
    private const int SoLanSaiToiDa = 5;
    private const int PhutKhoa = 15;
    private const int DoDaiMatKhauToiThieu = 8;

    private readonly AppDbContext _db;

    public NhanVienService(AppDbContext db) => _db = db;

    public async Task<KetQuaNhanVien> DangNhapAsync(string tenDangNhap, string matKhau,
                                                    CancellationToken ct = default)
    {
        var ten = (tenDangNhap ?? "").Trim().ToLowerInvariant();
        var now = MuiGio.Now;

        var nv = await _db.NhanViens.FirstOrDefaultAsync(x => x.TenDangNhap == ten, ct);

        // Thông báo giống nhau cho mọi trường hợp để không dò được tên đăng nhập
        const string loiChung = "Tên đăng nhập hoặc mật khẩu không đúng.";

        if (nv is null || !nv.TrangThai)
            return new KetQuaNhanVien(false, loiChung, null);

        if (nv.KhoaDen is { } khoa && khoa > now)
        {
            var conLai = Math.Max(1, (int)Math.Ceiling((khoa - now).TotalMinutes));
            return new KetQuaNhanVien(false,
                $"Tài khoản tạm khóa do sai mật khẩu nhiều lần. Thử lại sau {conLai} phút.", null);
        }

        if (!PasswordHasher.Verify(matKhau, nv.MatKhauHash))
        {
            nv.SoLanSai += 1;

            if (nv.SoLanSai >= SoLanSaiToiDa)
            {
                nv.KhoaDen = now.AddMinutes(PhutKhoa);
                nv.SoLanSai = 0;
            }

            await _db.SaveChangesAsync(ct);
            return new KetQuaNhanVien(false, loiChung, null);
        }

        nv.SoLanSai = 0;
        nv.KhoaDen = null;
        nv.LanDangNhapCuoi = now;

        // Nâng cấp hash cũ lên chuẩn hiện tại nếu cần
        if (PasswordHasher.CanRehash(nv.MatKhauHash))
            nv.MatKhauHash = PasswordHasher.Hash(matKhau);

        await _db.SaveChangesAsync(ct);

        return new KetQuaNhanVien(true, null, nv);
    }

    public async Task<IReadOnlyList<NhanVien>> DanhSachAsync(CancellationToken ct = default)
        => await _db.NhanViens.AsNoTracking()
            .OrderByDescending(x => x.TrangThai)
            .ThenBy(x => x.HoTen)
            .ToListAsync(ct);

    public async Task<(bool Ok, string? Loi)> TaoAsync(string tenDangNhap, string hoTen,
                                                       string? soDienThoai, string? matKhau,
                                                       CancellationToken ct = default)
    {
        var ten = (tenDangNhap ?? "").Trim().ToLowerInvariant();
        var mk = matKhau ?? "";

        if (!TenHopLe(ten))
            return (false, "Tên đăng nhập chỉ gồm chữ không dấu, số, dấu chấm/gạch (3–50 ký tự).");

        if (string.IsNullOrWhiteSpace(hoTen) || hoTen.Trim().Length < 2)
            return (false, "Vui lòng nhập họ tên nhân viên.");

        if (mk.Length < DoDaiMatKhauToiThieu)
            return (false, $"Mật khẩu tối thiểu {DoDaiMatKhauToiThieu} ký tự.");

        if (await _db.NhanViens.AnyAsync(x => x.TenDangNhap == ten, ct))
            return (false, "Tên đăng nhập đã được dùng.");

        _db.NhanViens.Add(new NhanVien
        {
            TenDangNhap = ten,
            HoTen = hoTen.Trim(),
            SoDienThoai = string.IsNullOrWhiteSpace(soDienThoai) ? null : soDienThoai.Trim(),
            MatKhauHash = PasswordHasher.Hash(mk),
            TrangThai = true,
            NgayTao = MuiGio.Now
        });

        await _db.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<(bool Ok, string? Loi)> DatLaiMatKhauAsync(int maNhanVien, string? matKhau,
                                                                 CancellationToken ct = default)
    {
        var mk = matKhau ?? "";

        if (mk.Length < DoDaiMatKhauToiThieu)
            return (false, $"Mật khẩu tối thiểu {DoDaiMatKhauToiThieu} ký tự.");

        var hash = PasswordHasher.Hash(mk);

        // Đặt lại mật khẩu cũng mở khóa tài khoản đang bị tạm khóa
        var affected = await _db.NhanViens
            .Where(x => x.MaNhanVien == maNhanVien)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.MatKhauHash, hash)
                .SetProperty(x => x.SoLanSai, 0)
                .SetProperty(x => x.KhoaDen, (DateTime?)null), ct);

        return affected == 0 ? (false, "Không tìm thấy nhân viên.") : (true, null);
    }

    public async Task<(bool Ok, string? Loi)> DoiTrangThaiAsync(int maNhanVien,
                                                                CancellationToken ct = default)
    {
        var nv = await _db.NhanViens.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaNhanVien == maNhanVien, ct);

        if (nv is null) return (false, "Không tìm thấy nhân viên.");

        var moi = !nv.TrangThai;

        // Khóa tài khoản: xóa luôn bộ đếm để lần mở lại không bị dính khóa cũ
        await _db.NhanViens
            .Where(x => x.MaNhanVien == maNhanVien)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TrangThai, moi)
                .SetProperty(x => x.SoLanSai, 0)
                .SetProperty(x => x.KhoaDen, (DateTime?)null), ct);

        return (true, null);
    }

    public async Task<bool> ConHoatDongAsync(int maNhanVien, CancellationToken ct = default)
        => await _db.NhanViens.AsNoTracking()
            .AnyAsync(x => x.MaNhanVien == maNhanVien && x.TrangThai, ct);

    /// <summary>Chỉ chữ thường không dấu, số, chấm, gạch — khớp CHECK trong CSDL.</summary>
    private static bool TenHopLe(string ten)
    {
        if (ten.Length is < 3 or > 50) return false;

        foreach (var c in ten)
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
                return false;

        return true;
    }
}

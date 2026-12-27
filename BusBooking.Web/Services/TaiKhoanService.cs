using System.Security.Claims;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

public sealed record KetQuaTaiKhoan(bool Ok, string? Loi, KhachHang? KhachHang);

public interface ITaiKhoanService
{
    /// <param name="daXacThucOtp">
    /// Đã xác thực OTP cho số điện thoại này chưa. Bắt buộc <c>true</c> khi "nhận"
    /// một hồ sơ cũ chưa có mật khẩu — nếu không, chỉ cần biết SĐT là chiếm được
    /// toàn bộ lịch sử đặt vé của người khác.
    /// </param>
    Task<KetQuaTaiKhoan> DangKyAsync(DangKyVm vm, bool daXacThucOtp, CancellationToken ct = default);
    Task<KetQuaTaiKhoan> DangNhapAsync(string soDienThoai, string matKhau, CancellationToken ct = default);
    Task<KhachHang?> LayTheoIdAsync(int maKhachHang, CancellationToken ct = default);

    /// <summary>
    /// Đặt lại mật khẩu sau khi đã xác thực OTP. Trả false khi không có tài khoản
    /// với số điện thoại đó (controller hiển thị thông báo chung, không lộ số nào
    /// đã đăng ký). Đặt lại thành công cũng mở khóa tài khoản đang bị tạm khóa do
    /// sai mật khẩu nhiều lần — OTP đã chứng minh quyền sở hữu số điện thoại.
    /// </summary>
    Task<bool> DatLaiMatKhauAsync(string soDienThoai, string matKhauMoi,
                                  CancellationToken ct = default);

    /// <summary>SĐT đã có hồ sơ nhưng chưa có mật khẩu -> cần OTP trước khi nhận.</summary>
    Task<bool> HoSoCuCanXacThucAsync(string soDienThoai, CancellationToken ct = default);
}

public sealed class TaiKhoanService : ITaiKhoanService
{
    private readonly AppDbContext _db;

    public TaiKhoanService(AppDbContext db) => _db = db;

    public async Task<KetQuaTaiKhoan> DangKyAsync(DangKyVm vm, bool daXacThucOtp,
                                                 CancellationToken ct = default)
    {
        var sdt = vm.SoDienThoai.Trim();
        var email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim().ToLowerInvariant();

        var daCo = await _db.KhachHangs.FirstOrDefaultAsync(x => x.SoDienThoai == sdt, ct);

        if (daCo is not null)
        {
            /* Số điện thoại đã tồn tại:
               - Nếu đã có mật khẩu -> tài khoản thật sự, từ chối.
               - Nếu chưa có mật khẩu -> hồ sơ khách vãng lai do nhân viên tạo hoặc
                 phát sinh từ đơn đặt vé trước đây. Chỉ cho "nhận" khi đã qua OTP. */
            if (!string.IsNullOrEmpty(daCo.MatKhauHash))
                return new KetQuaTaiKhoan(false,
                    "Số điện thoại này đã được đăng ký. Vui lòng đăng nhập hoặc dùng số khác.", null);

            if (!daXacThucOtp)
                return new KetQuaTaiKhoan(false,
                    "Số điện thoại này đã có hồ sơ. Vui lòng xác thực mã OTP để nhận lại hồ sơ.", null);

            daCo.HoTen = vm.HoTen.Trim();
            daCo.Email = email ?? daCo.Email;
            daCo.MatKhauHash = PasswordHasher.Hash(vm.MatKhau);

            await _db.SaveChangesAsync(ct);
            return new KetQuaTaiKhoan(true, null, daCo);
        }

        if (email is not null &&
            await _db.KhachHangs.AnyAsync(x => x.Email == email, ct))
            return new KetQuaTaiKhoan(false, "Email này đã được dùng cho tài khoản khác.", null);

        var khach = new KhachHang
        {
            HoTen = vm.HoTen.Trim(),
            SoDienThoai = sdt,
            Email = email,
            MatKhauHash = PasswordHasher.Hash(vm.MatKhau),
            NgayTao = MuiGio.Now,
            TrangThai = 1
        };

        _db.KhachHangs.Add(khach);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return new KetQuaTaiKhoan(false, "Không tạo được tài khoản. Vui lòng thử lại.", null);
        }

        return new KetQuaTaiKhoan(true, null, khach);
    }

    public async Task<KetQuaTaiKhoan> DangNhapAsync(string soDienThoai, string matKhau,
                                                    CancellationToken ct = default)
    {
        var sdt = soDienThoai.Trim();
        var now = MuiGio.Now;

        // Cần theo dõi entity để tăng số lần sai / mở khóa
        var khach = await _db.KhachHangs
            .FirstOrDefaultAsync(x => x.SoDienThoai == sdt, ct);

        // Thông báo lỗi giống nhau cho cả 2 trường hợp để không lộ SĐT nào đã đăng ký
        if (khach is null || khach.TrangThai != 1)
            return new KetQuaTaiKhoan(false, "Số điện thoại hoặc mật khẩu không đúng.", null);

        if (khach.KhoaDen is { } khoa && khoa > now)
        {
            var conLai = Math.Max(1, (int)Math.Ceiling((khoa - now).TotalMinutes));
            return new KetQuaTaiKhoan(false,
                $"Tài khoản đang tạm khóa do sai mật khẩu nhiều lần. Vui lòng thử lại sau {conLai} phút.",
                null);
        }

        if (!PasswordHasher.Verify(matKhau, khach.MatKhauHash))
        {
            khach.SoLanSai += 1;

            // Sai 5 lần liên tiếp -> khóa 15 phút
            if (khach.SoLanSai >= 5)
            {
                khach.KhoaDen = now.AddMinutes(15);
                khach.SoLanSai = 0;
            }

            await _db.SaveChangesAsync(ct);
            return new KetQuaTaiKhoan(false, "Số điện thoại hoặc mật khẩu không đúng.", null);
        }

        // Đăng nhập đúng -> reset bộ đếm / mở khóa
        if (khach.SoLanSai != 0 || khach.KhoaDen is not null)
        {
            khach.SoLanSai = 0;
            khach.KhoaDen = null;
            await _db.SaveChangesAsync(ct);
        }

        /* Nâng cấp hash cũ (100.000 vòng) lên chuẩn 600.000 vòng ngay khi khách đăng
           nhập thành công — không cần chờ đổi mật khẩu, và không làm gián đoạn gì. */
        if (PasswordHasher.CanRehash(khach.MatKhauHash))
        {
            var hashMoi = PasswordHasher.Hash(matKhau);

            await _db.KhachHangs
                .Where(x => x.MaKhachHang == khach.MaKhachHang)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.MatKhauHash, hashMoi), ct);
        }

        return new KetQuaTaiKhoan(true, null, khach);
    }

    public async Task<bool> HoSoCuCanXacThucAsync(string soDienThoai, CancellationToken ct = default)
    {
        var sdt = (soDienThoai ?? "").Trim();

        var khach = await _db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SoDienThoai == sdt, ct);

        return khach is not null && string.IsNullOrEmpty(khach.MatKhauHash);
    }

    public async Task<bool> DatLaiMatKhauAsync(string soDienThoai, string matKhauMoi,
                                               CancellationToken ct = default)
    {
        var sdt = soDienThoai.Trim();
        var khach = await _db.KhachHangs.FirstOrDefaultAsync(x => x.SoDienThoai == sdt, ct);

        if (khach is null) return false;

        khach.MatKhauHash = PasswordHasher.Hash(matKhauMoi);
        khach.SoLanSai = 0;
        khach.KhoaDen = null;

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<KhachHang?> LayTheoIdAsync(int maKhachHang, CancellationToken ct = default)
        => await _db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// Mã khách hàng của người đang đăng nhập (null nếu không phải khách).
    ///
    /// <para>
    /// BẮT BUỘC kiểm tra role trước khi đọc NameIdentifier: admin dùng "0" nhưng
    /// nhân viên soát vé dùng chính MaNhanVien — nếu chỉ so sánh > 0 thì nhân
    /// viên số 1 sẽ được coi là khách hàng số 1 và xem được đơn của người khác.
    /// </para>
    /// </summary>
    public static int? MaKhachHang(this ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return null;
        if (!user.IsInRole(VaiTro.KhachHang)) return null;

        var raw = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }

    public static string? HoTen(this ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated == true ? user.Identity.Name : null;

    /// <summary>Người dùng hiện tại có được soát vé / thu tiền mặt không.</summary>
    public static bool CoTheSoatVe(this ClaimsPrincipal? user)
        => user is not null && (user.IsInRole(VaiTro.SoatVe) || user.IsInRole(VaiTro.QuanTri));
}

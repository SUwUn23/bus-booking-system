using System.Security.Claims;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Controllers;

/// <summary>
/// Khu vực tài khoản của khách hàng: /tai-khoan?tab=...
/// Chỉ khách đã đăng nhập mới vào được (admin có NameIdentifier = 0 nên bị chặn).
/// </summary>
[Authorize]
public sealed class HoSoController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDiemThuongService _diem;
    private readonly IWebHostEnvironment _env;

    public HoSoController(AppDbContext db, IDiemThuongService diem, IWebHostEnvironment env)
    {
        _db = db;
        _diem = diem;
        _env = env;
    }

    [HttpGet("/tai-khoan")]
    public async Task<IActionResult> Index(string tab = "thong-tin",
                                           string trangThai = "hien-tai",
                                           int trang = 1,
                                           CancellationToken ct = default)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
        {
            /* Admin và nhân viên soát vé không có MaKhachHang nên không dùng được
               trang hồ sơ khách. Đưa họ về đúng khu thay vì về /dang-nhap — nếu
               không, /dang-nhap lại chuyển ngược về /tai-khoan (qua ReturnUrl) và
               sinh vòng lặp chuyển hướng vô hạn. */
            if (User.IsInRole(VaiTro.QuanTri))
                return RedirectToAction("Index", "Admin");

            if (User.IsInRole(VaiTro.SoatVe))
                return RedirectToAction("Index", "SoatVe");

            return RedirectToAction("DangNhap", "TaiKhoan", new { returnUrl = "/tai-khoan" });
        }

        var khach = await _db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang.Value, ct);

        if (khach is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        // Chỉ nhận các tab có thật, tránh render tab lạ từ query string
        string[] hopLe = { "thong-tin", "don-hang", "diem-thuong", "uu-dai", "danh-gia", "gop-y", "tuyen-dung" };
        var tabHienTai = hopLe.Contains(tab) ? tab : "thong-tin";
        ViewData["Tab"] = tabHienTai;

        if (tabHienTai == "don-hang")
        {
            await NapDonHangAsync(maKhachHang.Value, trangThai, trang, ct);
        }
        else if (tabHienTai is "diem-thuong" or "uu-dai")
        {
            ViewData["DiemSu"] = await _diem.LichSuAsync(maKhachHang.Value, ct);
            ViewData["MaKhaDung"] = await _diem.MaKhaDungAsync(maKhachHang.Value, ct);
            ViewData["MaDoiDiem"] = await _diem.MaDoiDiemAsync(ct);
        }
        else if (tabHienTai == "danh-gia")
        {
            await NapDanhGiaAsync(maKhachHang.Value, ct);
        }

        return View(khach);
    }

    /* ==================== ẢNH ĐẠI DIỆN ==================== */

    [HttpPost("/tai-khoan/doi-avatar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiAvatar(IFormFile? anh, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        if (anh is null || anh.Length == 0)
        {
            TempData["Loi"] = "Vui lòng chọn ảnh đại diện.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        if (anh.Length > 2 * 1024 * 1024)
        {
            TempData["Loi"] = "Ảnh tối đa 2MB.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        /* Kiểm tra NỘI DUNG chứ không chỉ phần mở rộng tên file: đổi tên
           "doc.html" thành "anh.png" là qua được bước kiểm tra đuôi. */
        byte[] noiDung;
        await using (var ms = new MemoryStream())
        {
            await anh.CopyToAsync(ms, ct);
            noiDung = ms.ToArray();
        }

        var dinhDang = NhanDienAnh(noiDung);
        if (dinhDang is null)
        {
            TempData["Loi"] = "Tệp không phải ảnh JPG, PNG hoặc WebP hợp lệ.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        var khach = await _db.KhachHangs
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);

        if (khach is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        var thuMuc = Path.Combine(_env.WebRootPath, "images", "avatars");
        Directory.CreateDirectory(thuMuc);

        // Đuôi file lấy theo định dạng thật đã nhận diện, không lấy theo tên tải lên
        var ten = $"{maKhachHang}-{Guid.NewGuid():N}.{dinhDang}";
        await System.IO.File.WriteAllBytesAsync(Path.Combine(thuMuc, ten), noiDung, ct);

        XoaAnhCu(khach.AnhDaiDien);

        khach.AnhDaiDien = $"/images/avatars/{ten}";
        await _db.SaveChangesAsync(ct);

        await CapNhatCookieAsync(khach.AnhDaiDien);

        TempData["ThongBao"] = "Đã cập nhật ảnh đại diện.";
        return Redirect("/tai-khoan?tab=thong-tin");
    }

    /// <summary>
    /// Nhận diện ảnh bằng "magic bytes" ở đầu tệp.
    /// Trả về đuôi file tương ứng, hoặc <c>null</c> nếu không phải ảnh được hỗ trợ.
    /// </summary>
    private static string? NhanDienAnh(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF)
            return "jpg";

        if (d.Length >= 8 &&
            d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47 &&
            d[4] == 0x0D && d[5] == 0x0A && d[6] == 0x1A && d[7] == 0x0A)
            return "png";

        if (d.Length >= 12 &&
            d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' &&
            d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P')
            return "webp";

        return null;
    }

    [HttpPost("/tai-khoan/xoa-avatar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaAvatar(CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        var khach = await _db.KhachHangs
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);

        if (khach is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        XoaAnhCu(khach.AnhDaiDien);

        khach.AnhDaiDien = null;
        await _db.SaveChangesAsync(ct);

        await CapNhatCookieAsync(null);

        TempData["ThongBao"] = "Đã xóa ảnh đại diện.";
        return Redirect("/tai-khoan?tab=thong-tin");
    }

    /* ==================== ĐỔI MẬT KHẨU ==================== */

    [HttpPost("/tai-khoan/doi-mat-khau")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("doi-mat-khau")]
    public async Task<IActionResult> DoiMatKhau(string? matKhauCu, string? matKhauMoi,
                                                string? xacNhanMatKhau, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        if (string.IsNullOrWhiteSpace(matKhauCu) || string.IsNullOrWhiteSpace(matKhauMoi))
        {
            TempData["Loi"] = "Vui lòng nhập đầy đủ mật khẩu.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        if (matKhauMoi.Length < 8)
        {
            TempData["Loi"] = "Mật khẩu mới tối thiểu 8 ký tự.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        if (!string.Equals(matKhauMoi, xacNhanMatKhau, StringComparison.Ordinal))
        {
            TempData["Loi"] = "Mật khẩu xác nhận không khớp.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        if (string.Equals(matKhauMoi, matKhauCu, StringComparison.Ordinal))
        {
            TempData["Loi"] = "Mật khẩu mới phải khác mật khẩu hiện tại.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        var khach = await _db.KhachHangs
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);

        if (khach is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        if (!PasswordHasher.Verify(matKhauCu, khach.MatKhauHash))
        {
            TempData["Loi"] = "Mật khẩu hiện tại không đúng.";
            return Redirect("/tai-khoan?tab=thong-tin");
        }

        khach.MatKhauHash = PasswordHasher.Hash(matKhauMoi);

        // Đổi được mật khẩu = chứng minh sở hữu tài khoản -> mở khóa nếu đang bị tạm khóa
        khach.SoLanSai = 0;
        khach.KhoaDen = null;

        await _db.SaveChangesAsync(ct);

        TempData["ThongBao"] = "Đã đổi mật khẩu thành công.";
        return Redirect("/tai-khoan?tab=thong-tin");
    }

    private void XoaAnhCu(string? duongDan)
    {
        if (string.IsNullOrWhiteSpace(duongDan) ||
            !duongDan.StartsWith("/images/avatars/", StringComparison.OrdinalIgnoreCase))
            return;

        var file = Path.Combine(_env.WebRootPath,
            duongDan.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

        if (System.IO.File.Exists(file))
            System.IO.File.Delete(file);
    }

    /// <summary>Ghi lại cookie đăng nhập để header hiển thị ảnh mới ngay.</summary>
    private async Task CapNhatCookieAsync(string? anhDaiDien)
    {
        var claims = User.Claims.Where(c => c.Type != "AnhDaiDien").ToList();

        if (!string.IsNullOrWhiteSpace(anhDaiDien))
            claims.Add(new Claim("AnhDaiDien", anhDaiDien));

        var identity = new ClaimsIdentity(claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }

    [HttpPost("/tai-khoan/danh-gia")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GuiDanhGia(int maDatCho, byte soSao, string? binhLuan,
                                                CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        if (soSao < 1 || soSao > 5)
        {
            TempData["Loi"] = "Vui lòng chọn từ 1 đến 5 sao.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho
                                      && x.MaKhachHang == maKhachHang, ct);

        if (don is null)
        {
            TempData["Loi"] = "Không tìm thấy đơn hàng.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        if (don.TrangThai != 1)
        {
            TempData["Loi"] = "Chỉ đánh giá chuyến đã thanh toán.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        var now = MuiGio.Now;
        var homNay = DateOnly.FromDateTime(now);
        var bayGio = TimeOnly.FromDateTime(now);

        var daKhoiHanh = don.Chuyen.NgayDi < homNay
                         || (don.Chuyen.NgayDi == homNay && don.Chuyen.GioKhoiHanh < bayGio);

        if (!daKhoiHanh)
        {
            TempData["Loi"] = "Chỉ đánh giá sau khi chuyến đã khởi hành.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        if (await _db.DanhGias.AnyAsync(d => d.MaDatCho == maDatCho, ct))
        {
            TempData["Loi"] = "Bạn đã đánh giá chuyến này rồi.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        /* Chặn ngay lúc gửi: bình luận hiện công khai ở trang chủ. */
        if (NoiDungGuard.CoTuTuc(binhLuan))
        {
            TempData["Loi"] = "Nội dung đánh giá chứa từ ngữ không phù hợp. Vui lòng viết lại.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        var maNhaXe = don.Chuyen.Xe.MaNhaXe;
        if (maNhaXe is null)
        {
            TempData["Loi"] = "Chuyến này chưa gắn nhà xe nên chưa thể đánh giá.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        _db.DanhGias.Add(new DanhGia
        {
            MaKhachHang = maKhachHang.Value,
            MaNhaXe = maNhaXe.Value,
            MaDatCho = maDatCho,
            SoSao = soSao,
            BinhLuan = string.IsNullOrWhiteSpace(binhLuan) ? null : binhLuan.Trim(),
            TrangThai = 1,
            NgayTao = now
        });

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            /* Unique index UX_DanhGia_MaDatCho chặn trường hợp hai tab gửi cùng lúc:
               bước kiểm tra "đã đánh giá chưa" ở trên là check-then-act. */
            _db.ChangeTracker.Clear();
            TempData["Loi"] = "Bạn đã đánh giá chuyến này rồi.";
            return Redirect("/tai-khoan?tab=danh-gia");
        }

        await CapNhatDiemNhaXeAsync(maNhaXe.Value, soSao, ct);

        TempData["ThongBao"] = "Cảm ơn bạn đã đánh giá chuyến đi!";
        return Redirect("/tai-khoan?tab=danh-gia");
    }

    private async Task NapDanhGiaAsync(int maKhachHang, CancellationToken ct)
    {
        var now = MuiGio.Now;
        var homNay = DateOnly.FromDateTime(now);
        var bayGio = TimeOnly.FromDateTime(now);

        var daDi = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen)
            .Include(x => x.Chuyen).ThenInclude(c => c.Xe).ThenInclude(e => e.NhaXe)
            .Where(x => x.MaKhachHang == maKhachHang && x.TrangThai == 1)
            .ToListAsync(ct);

        var daDanhGia = await _db.DanhGias.AsNoTracking()
            .Where(d => d.MaKhachHang == maKhachHang && d.MaDatCho != null)
            .Select(d => d.MaDatCho!.Value)
            .ToListAsync(ct);

        var chuaDanhGia = daDi
            .Where(x => (x.Chuyen.NgayDi < homNay
                         || (x.Chuyen.NgayDi == homNay && x.Chuyen.GioKhoiHanh < bayGio))
                        && !daDanhGia.Contains(x.MaDatCho))
            .OrderByDescending(x => x.Chuyen.NgayDi).ThenByDescending(x => x.Chuyen.GioKhoiHanh)
            .Take(20)
            .ToList();

        var cuaToi = await _db.DanhGias.AsNoTracking()
            .Include(d => d.NhaXe)
            .Include(d => d.DatCho).ThenInclude(x => x!.Chuyen).ThenInclude(c => c.Tuyen)
            .Where(d => d.MaKhachHang == maKhachHang)
            .OrderByDescending(d => d.NgayTao)
            .Take(30)
            .ToListAsync(ct);

        ViewData["ChuyenChuaDanhGia"] = chuaDanhGia;
        ViewData["DanhGiaCuaToi"] = cuaToi;
    }

    /// <summary>
    /// Cập nhật điểm trung bình của nhà xe bằng MỘT câu UPDATE nguyên tử.
    /// Cách cũ đọc entity rồi ghi lại (diemCu*soCu + soSao)/soMoi: hai khách đánh giá
    /// cùng lúc sẽ cùng đọc một giá trị cũ và ghi đè nhau -> mất một lượt.
    ///
    /// Giữ công thức cộng dồn (không dùng AVG) vì bảng NhaXe có sẵn số lượng đánh giá
    /// lịch sử lớn hơn số dòng thật trong bảng DanhGia; AVG sẽ kéo điểm về 1-2 lượt.
    /// </summary>
    private async Task CapNhatDiemNhaXeAsync(int maNhaXe, int soSao, CancellationToken ct)
    {
        await _db.NhaXes
            .Where(x => x.MaNhaXe == maNhaXe)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.DiemDanhGia,
                    x => Math.Round((x.DiemDanhGia * x.SoDanhGia + soSao) / (x.SoDanhGia + 1), 1))
                .SetProperty(x => x.SoDanhGia, x => x.SoDanhGia + 1), ct);
    }

    [HttpPost("/tai-khoan/doi-diem")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiDiem(int maGiamGia, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan");

        var kq = await _diem.DoiDiemAsync(maKhachHang.Value, maGiamGia, ct);

        TempData[kq.Ok ? "ThongBao" : "Loi"] = kq.ThongBao;
        return Redirect("/tai-khoan?tab=diem-thuong");
    }

    /// <summary>
    /// Chia đơn của khách thành 3 nhóm hiển thị ở mục "Đơn hàng của tôi".
    /// - Đã hủy : TrangThai 2 (khách hủy) hoặc 3 (hết hạn thanh toán)
    /// - Đã đi   : đã thanh toán và giờ khởi hành đã qua
    /// - Hiện tại: phần còn lại (chờ thanh toán, hoặc đã thanh toán và còn sắp đi)
    ///
    /// Việc lọc + đếm + phân trang đều chạy trong SQL: khách có thể có hàng trăm
    /// đơn, không thể nạp hết vào bộ nhớ rồi mới Skip/Take.
    /// </summary>
    private async Task NapDonHangAsync(int maKhachHang, string trangThai, int trang,
                                       CancellationToken ct)
    {
        var now = MuiGio.Now;
        var homNay = DateOnly.FromDateTime(now);
        var bayGio = TimeOnly.FromDateTime(now);

        // Chốt phạm vi dữ liệu ngay từ câu truy vấn gốc
        var coSo = _db.DatChos.AsNoTracking()
            .Where(x => x.MaKhachHang == maKhachHang);

        var qDaHuy = coSo.Where(d => d.TrangThai == 2 || d.TrangThai == 3
                                      || d.TrangThai == TrangThaiDon.KhongDen);

        var qDaDi = coSo.Where(d => d.TrangThai == 1 &&
            (d.Chuyen.NgayDi < homNay ||
             (d.Chuyen.NgayDi == homNay && d.Chuyen.GioKhoiHanh < bayGio)));

        /* "Hiện tại" gồm cả đơn thu tiền tại xe chưa thu: khách vẫn còn việc phải
           làm (trả tiền khi lên xe), chỉ khi quá giờ mà không thu được thì job nền
           chuyển sang "Không đến" và đơn rơi sang tab đã kết thúc. */
        var qHienTai = coSo.Where(d => d.TrangThai != 2 && d.TrangThai != 3
                                       && d.TrangThai != TrangThaiDon.KhongDen &&
            !(d.Chuyen.NgayDi < homNay ||
              (d.Chuyen.NgayDi == homNay && d.Chuyen.GioKhoiHanh < bayGio)));

        string[] hopLe = { "hien-tai", "da-di", "da-huy" };
        var ttHienTai = hopLe.Contains(trangThai) ? trangThai : "hien-tai";
        ViewData["TrangThai"] = ttHienTai;

        var qDangXem = ttHienTai switch
        {
            "da-di" => qDaDi,
            "da-huy" => qDaHuy,
            _ => qHienTai
        };

        var qSapXep = ttHienTai switch
        {
            "da-di" => qDangXem.OrderByDescending(d => d.Chuyen.NgayDi)
                               .ThenByDescending(d => d.Chuyen.GioKhoiHanh),
            "da-huy" => qDangXem.OrderByDescending(d => d.NgayCapNhat ?? d.NgayTao),
            _ => qDangXem.OrderBy(d => d.Chuyen.NgayDi).ThenBy(d => d.Chuyen.GioKhoiHanh)
        };

        // Đếm cho cả 3 tab (3 câu COUNT nhẹ, không kéo dữ liệu về)
        ViewData["SoHienTai"] = await qHienTai.CountAsync(ct);
        ViewData["SoDaDi"] = await qDaDi.CountAsync(ct);
        ViewData["SoDaHuy"] = await qDaHuy.CountAsync(ct);

        const int moiTrang = 10;
        var tongSo = await qDangXem.CountAsync(ct);
        var soTrang = Math.Max(1, (int)Math.Ceiling(tongSo / (double)moiTrang));
        var trangHienTai = Math.Clamp(trang, 1, soTrang);

        ViewData["DonDangXem"] = await qSapXep
            .Skip((trangHienTai - 1) * moiTrang)
            .Take(moiTrang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .ToListAsync(ct);

        ViewData["TongSo"] = tongSo;
        ViewData["TrangHienTai"] = trangHienTai;
        ViewData["SoTrang"] = soTrang;
    }
}

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Controllers;

/// <summary>
/// Tài khoản quản trị đọc từ cấu hình. KHÔNG còn mật khẩu mặc định trong code:
/// thiếu cấu hình thì đăng nhập admin bị khóa hoàn toàn (fail-closed).
///
/// Ưu tiên <see cref="MatKhauHash"/> (PBKDF2, cùng định dạng với mật khẩu khách).
/// <see cref="MatKhau"/> dạng chữ trần chỉ giữ để tương thích cũ, so sánh
/// constant-time và sẽ bị cảnh báo lúc khởi động.
/// </summary>
public sealed class AdminOptions
{
    /* ---- Tài khoản chính (giữ nguyên khóa cũ để không phá cấu hình đang chạy) ---- */
    public string TenDangNhap { get; set; } = "";
    public string MatKhau { get; set; } = "";
    public string MatKhauHash { get; set; } = "";

    /// <summary>
    /// Tài khoản quản trị BỔ SUNG. Mỗi phần tử cùng định dạng với tài khoản chính:
    /// <code>
    /// "DanhSach": [ { "TenDangNhap": "quantri", "MatKhauHash": "600000...." } ]
    /// </code>
    /// Để riêng danh sách thay vì đổi hẳn sang mảng: cấu hình đang chạy trên host
    /// vẫn đọc được y nguyên, không phải sửa lại.
    /// </summary>
    public List<TaiKhoanQuanTri> DanhSach { get; set; } = new();

    /// <summary>Một tài khoản quản trị trong cấu hình.</summary>
    public sealed class TaiKhoanQuanTri
    {
        public string TenDangNhap { get; set; } = "";
        public string MatKhau { get; set; } = "";
        public string MatKhauHash { get; set; } = "";

        public bool CoMatKhau => !string.IsNullOrWhiteSpace(MatKhauHash)
                                 || !string.IsNullOrWhiteSpace(MatKhau);
        public bool DungHash => !string.IsNullOrWhiteSpace(MatKhauHash);
    }

    /// <summary>Mọi tài khoản đã khai báo và có đủ tên + mật khẩu.</summary>
    private IEnumerable<TaiKhoanQuanTri> TatCa()
    {
        if (!string.IsNullOrWhiteSpace(TenDangNhap)
            && (!string.IsNullOrWhiteSpace(MatKhauHash) || !string.IsNullOrWhiteSpace(MatKhau)))
        {
            yield return new TaiKhoanQuanTri
            {
                TenDangNhap = TenDangNhap,
                MatKhau = MatKhau,
                MatKhauHash = MatKhauHash
            };
        }

        foreach (var tk in DanhSach)
        {
            if (string.IsNullOrWhiteSpace(tk.TenDangNhap) || !tk.CoMatKhau) continue;
            yield return tk;
        }
    }

    public bool DaCauHinh => TatCa().Any();

    /// <summary>
    /// Có tài khoản nào dùng mật khẩu chữ trần không. Chỉ cần MỘT tài khoản chữ
    /// trần là cảnh báo — mật khẩu đọc được trong file cấu hình.
    /// </summary>
    public bool DungMatKhauHash => TatCa().All(tk => tk.DungHash);

    /// <summary>
    /// Kiểm tra đăng nhập. Tên đăng nhập trùng nhau thì tài khoản khai báo TRƯỚC
    /// thắng (tài khoản chính trước, rồi tới DanhSach theo thứ tự).
    /// </summary>
    public bool KiemTra(string tenDangNhap, string matKhau)
    {
        if (string.IsNullOrWhiteSpace(tenDangNhap) || string.IsNullOrEmpty(matKhau))
            return false;

        foreach (var tk in TatCa())
        {
            if (!string.Equals(tenDangNhap, tk.TenDangNhap, StringComparison.Ordinal)) continue;

            if (tk.DungHash)
                return PasswordHasher.Verify(matKhau, tk.MatKhauHash);

            // Chữ trần: so sánh constant-time để không lộ độ dài/ký tự qua thời gian
            var a = Encoding.UTF8.GetBytes(matKhau);
            var b = Encoding.UTF8.GetBytes(tk.MatKhau);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }

        return false;
    }
}

/// <summary>
/// Đăng nhập / đăng ký.
///
/// <para>
/// MỘT cửa đăng nhập cho cả ba vai trò tại <c>/dang-nhap</c>: thử lần lượt quản
/// trị (appsettings) → nhân viên soát vé (bảng NhanVien) → khách hàng (bảng
/// KhachHang). Cùng một cookie, khác Role, nên phân quyền vẫn nằm ở
/// <c>[Authorize(Roles = ...)]</c> chứ không dựa vào việc giấu trang.
/// </para>
///
/// <para>
/// Các đường dẫn cũ <c>/admin/dang-nhap</c> và <c>/soat-ve/dang-nhap</c> chỉ còn
/// là chuyển hướng về đây.
/// </para>
/// </summary>
public class TaiKhoanController : Controller
{
    private readonly ITaiKhoanService _taiKhoan;
    private readonly IOtpService _otp;
    private readonly AdminOptions _admin;
    private readonly INhanVienService _nhanVien;
    private readonly DangKyTamStore _dangKyTam;
    private readonly ILogger<TaiKhoanController> _log;

    public TaiKhoanController(ITaiKhoanService taiKhoan, IOtpService otp, IOptions<AdminOptions> admin,
                              INhanVienService nhanVien, DangKyTamStore dangKyTam,
                              ILogger<TaiKhoanController> log)
    {
        _taiKhoan = taiKhoan;
        _otp = otp;
        _admin = admin.Value;
        _nhanVien = nhanVien;
        _dangKyTam = dangKyTam;
        _log = log;
    }

    /* ==================== ĐĂNG NHẬP (dùng chung ba vai trò) ==================== */

    /* Một cửa duy nhất cho khách hàng, quản trị và nhân viên soát vé.
       Cả ba dùng chung một cookie; quyền vẫn do [Authorize(Roles = ...)] quyết
       định, nên gộp trang đăng nhập KHÔNG làm yếu khu quản trị. */

    [HttpGet("/dang-nhap")]
    public IActionResult DangNhap(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            // Đã đăng nhập rồi thì về đúng khu của mình, không hiện lại form.
            var vaiTro = User.IsInRole(VaiTro.QuanTri) ? VaiTro.QuanTri
                       : User.IsInRole(VaiTro.SoatVe) ? VaiTro.SoatVe
                       : VaiTro.KhachHang;

            /* Admin/soát vé KHÔNG có MaKhachHang nên không dùng được các trang
               chỉ dành cho khách (/tai-khoan, /chuyen-xe/.../so-do-ghe, /dat-ve/huy/...).
               Những trang đó khi thấy thiếu MaKhachHang lại redirect về đây kèm
               ReturnUrl trỏ ngược chính chúng; nếu tôn trọng ReturnUrl thì hai
               bên đẩy qua lại mãi (ERR_TOO_MANY_REDIRECTS). Với người dùng nội
               bộ, bỏ qua ReturnUrl và về khu của họ. */
            if (User.MaKhachHang() is null)
                return Redirect(ChuyenHuongHelper.MacDinhTheoVaiTro(vaiTro));

            return ChuyenTheoVaiTro(vaiTro, returnUrl);
        }

        return View(new DangNhapVm { ReturnUrl = returnUrl });
    }

    [HttpPost("/dang-nhap")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("dang-nhap")]
    public async Task<IActionResult> DangNhap(DangNhapVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(vm);

        var ten = (vm.TenDangNhap ?? "").Trim();
        var matKhau = vm.MatKhau ?? "";

        /* Thứ tự kiểm tra cố định:
             1. Quản trị  — tài khoản trong appsettings (không nằm trong CSDL)
             2. Soát vé   — bảng NhanVien
             3. Khách     — bảng KhachHang, tra theo số điện thoại

           Số điện thoại chỉ gồm chữ số nên không bao giờ trùng tên đăng nhập
           quản trị; nhờ vậy thứ tự này không gây nhập nhằng. */

        if (_admin.DaCauHinh && _admin.KiemTra(ten, matKhau))
        {
            if (!_admin.DungMatKhauHash)
                _log.LogWarning("Admin đang dùng mật khẩu chữ trần trong appsettings. " +
                                "Hãy chuyển sang Admin:MatKhauHash (PBKDF2).");

            await DangNhapQuanTriAsync(ten);
            return ChuyenTheoVaiTro(VaiTro.QuanTri, vm.ReturnUrl);
        }

        var nv = await _nhanVien.DangNhapAsync(ten, matKhau, ct);
        if (nv is { Ok: true, NhanVien: not null })
        {
            await DangNhapNhanVienAsync(nv.NhanVien);
            return ChuyenTheoVaiTro(VaiTro.SoatVe, vm.ReturnUrl);
        }

        var kh = await _taiKhoan.DangNhapAsync(ten, matKhau, ct);
        if (kh is { Ok: true, KhachHang: not null })
        {
            await DangNhapCookieAsync(kh.KhachHang, VaiTro.KhachHang);
            return ChuyenTheoVaiTro(VaiTro.KhachHang, vm.ReturnUrl);
        }

        /* Một thông báo duy nhất cho mọi trường hợp: không cho biết sai tên hay
           sai mật khẩu, cũng không cho biết tài khoản thuộc vai trò nào.
           Chi tiết chỉ ghi vào log phía máy chủ. */
        _log.LogWarning("Đăng nhập thất bại cho {Ten} từ {Ip}",
            ten, HttpContext.Connection.RemoteIpAddress);

        vm.ThongBaoLoi = "Sai thông tin đăng nhập.";
        return View(vm);
    }

    /* ==================== KHÁCH HÀNG: ĐĂNG KÝ ==================== */

    [HttpGet("/dang-ky")]
    public IActionResult DangKy() => View(new DangKyVm());

    /// <summary>
    /// Đăng ký. Có một nhánh đặc biệt: số điện thoại đã tồn tại trong hệ thống
    /// nhưng CHƯA có mật khẩu (hồ sơ khách vãng lai / đơn đặt vé cũ). Nhánh này
    /// cho phép "nhận" lại hồ sơ, nên BẮT BUỘC phải qua OTP — nếu không, ai biết
    /// số điện thoại là chiếm được toàn bộ lịch sử đặt vé của người khác.
    /// </summary>
    [HttpPost("/dang-ky")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("dang-ky")]
    public async Task<IActionResult> DangKy(DangKyVm vm, string? guiLai, CancellationToken ct)
    {
        /* Bước 2 (đang chờ OTP): dữ liệu đã nhập ở bước 1 nằm phía máy chủ, client
           chỉ giữ token. Khôi phục TRƯỚC khi validate — nếu không, các ô mật khẩu
           trống sẽ làm ModelState invalid và khách buộc phải gõ lại mật khẩu. */
        if (!string.IsNullOrEmpty(vm.TamToken))
        {
            var tam = _dangKyTam.Lay(vm.TamToken);

            if (tam is null)
            {
                ModelState.Clear();
                return View(new DangKyVm
                {
                    ThongBaoLoi = "Phiên xác thực đã hết hạn. Vui lòng nhập lại thông tin đăng ký."
                });
            }

            vm.HoTen = tam.HoTen;
            vm.SoDienThoai = tam.SoDienThoai;
            vm.Email = tam.Email;
            vm.MatKhau = tam.MatKhau;
            vm.XacNhanMatKhau = tam.XacNhanMatKhau;
            vm.DaGuiOtp = true;
            ModelState.Clear();
        }

        if (!ModelState.IsValid) return View(vm);

        var canOtp = await _taiKhoan.HoSoCuCanXacThucAsync(vm.SoDienThoai, ct);

        if (canOtp)
        {
            var daGui = vm.DaGuiOtp || guiLai == "1";

            if (!daGui)
            {
                // Lần đầu chạm hồ sơ cũ: gửi mã và mở ô OTP, giữ nguyên dữ liệu đã nhập
                await _otp.GuiOtpAsync(vm.SoDienThoai, ct);
                vm.DaGuiOtp = true;
                vm.TamToken = _dangKyTam.Luu(vm);
                vm.ThongBaoLoi = null;
                vm.ThongBaoThanhCong =
                    "Số điện thoại này đã có hồ sơ đặt vé trước đây. " +
                    "Nhập mã xác thực đã gửi để nhận lại hồ sơ đó.";
                return View(vm);
            }

            if (guiLai == "1")
            {
                await _otp.GuiOtpAsync(vm.SoDienThoai, ct);
                vm.DaGuiOtp = true;
                vm.ThongBaoLoi = null;
                vm.ThongBaoThanhCong = "Đã gửi lại mã xác thực. Mã có hiệu lực 5 phút.";
                return View(vm);
            }

            if (string.IsNullOrWhiteSpace(vm.Otp))
            {
                vm.DaGuiOtp = true;
                vm.ThongBaoLoi = "Vui lòng nhập mã xác thực đã gửi tới số điện thoại.";
                return View(vm);
            }

            if (!_otp.XacThuc(vm.SoDienThoai, vm.Otp))
            {
                vm.DaGuiOtp = true;
                vm.ThongBaoLoi = "Mã xác thực không đúng hoặc đã hết hạn. Bấm \"Gửi lại mã\" để lấy mã mới.";
                return View(vm);
            }

            _log.LogInformation("Nhận hồ sơ cũ cho SĐT {Sdt} sau khi xác thực OTP", vm.SoDienThoai);
        }

        var ketQua = await _taiKhoan.DangKyAsync(vm, canOtp, ct);

        if (!ketQua.Ok || ketQua.KhachHang is null)
        {
            vm.ThongBaoLoi = ketQua.Loi;
            return View(vm);
        }

        _dangKyTam.Xoa(vm.TamToken);

        // Đăng ký xong đăng nhập luôn, đưa về trang chủ để chọn chuyến
        await DangNhapCookieAsync(ketQua.KhachHang, "KhachHang");
        TempData["ThongBao"] = $"Chào mừng {ketQua.KhachHang.HoTen}! Tài khoản của bạn đã sẵn sàng.";
        return RedirectToAction("Index", "Home");
    }

    /* ==================== QUÊN MẬT KHẨU ==================== */

    /* Trước đây hệ thống KHÔNG có đường nào lấy lại mật khẩu. Số điện thoại là
       tên đăng nhập duy nhất, nên khách quên mật khẩu là mất vĩnh viễn quyền
       truy cập vé của chính mình. Luồng dưới đây dùng lại IOtpService đã có
       (cùng cơ chế với đăng ký): gửi mã tới SĐT, xác thực, rồi đặt mật khẩu mới. */

    [HttpGet("/quen-mat-khau")]
    public IActionResult QuenMatKhau() => View(new QuenMatKhauVm());

    [HttpPost("/quen-mat-khau")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("doi-mat-khau")]
    public async Task<IActionResult> QuenMatKhau(QuenMatKhauVm vm, string? guiLai,
                                                 CancellationToken ct)
    {
        // Bước 1: gửi mã (lần đầu hoặc gửi lại)
        if (!vm.DaGuiOtp || guiLai == "1")
        {
            if (!ModelState.IsValid)
            {
                ModelState.Remove(nameof(vm.Otp));
                ModelState.Remove(nameof(vm.MatKhauMoi));
                ModelState.Remove(nameof(vm.XacNhanMatKhau));
                return View(vm);
            }

            await _otp.GuiOtpAsync(vm.SoDienThoai, ct);
            vm.DaGuiOtp = true;
            vm.Otp = null;
            vm.MatKhauMoi = null;
            vm.XacNhanMatKhau = null;
            vm.ThongBaoLoi = null;
            vm.ThongBaoThanhCong = guiLai == "1"
                ? "Đã gửi lại mã xác thực. Mã có hiệu lực 5 phút."
                : "Mã xác thực đã được gửi tới số điện thoại của bạn. Mã có hiệu lực 5 phút.";
            ModelState.Clear();
            return View(vm);
        }

        // Bước 2: xác thực mã rồi đặt mật khẩu mới
        vm.DaGuiOtp = true;

        if (string.IsNullOrWhiteSpace(vm.Otp))
        {
            vm.ThongBaoLoi = "Vui lòng nhập mã xác thực đã gửi tới số điện thoại.";
            return View(vm);
        }

        /* Kiểm mật khẩu TRƯỚC khi gọi XacThuc: XacThuc xóa mã khi đúng, nên nếu
           kiểm sau thì một lần gõ nhầm ô xác nhận sẽ đốt luôn mã và buộc khách
           phải xin mã mới. */
        if (string.IsNullOrWhiteSpace(vm.MatKhauMoi) || vm.MatKhauMoi.Length < 8)
        {
            vm.ThongBaoLoi = "Mật khẩu mới tối thiểu 8 ký tự.";
            return View(vm);
        }

        if (!string.Equals(vm.MatKhauMoi, vm.XacNhanMatKhau, StringComparison.Ordinal))
        {
            vm.ThongBaoLoi = "Mật khẩu xác nhận không khớp.";
            return View(vm);
        }

        if (!_otp.XacThuc(vm.SoDienThoai, vm.Otp))
        {
            vm.ThongBaoLoi = "Mã xác thực không đúng hoặc đã hết hạn. "
                           + "Bấm \"Gửi lại mã\" để lấy mã mới.";
            return View(vm);
        }

        var ok = await _taiKhoan.DatLaiMatKhauAsync(vm.SoDienThoai, vm.MatKhauMoi, ct);

        if (!ok)
        {
            /* Mã đã đúng nghĩa là người dùng đang giữ số điện thoại này, nên nói
               thẳng là không có tài khoản — không lộ gì thêm cho người khác. */
            vm.ThongBaoLoi = "Số điện thoại này chưa có tài khoản. "
                           + "Bạn kiểm tra lại số, hoặc đăng ký mới.";
            return View(vm);
        }

        _log.LogInformation("Đặt lại mật khẩu qua OTP cho SĐT {Sdt}", vm.SoDienThoai);
        TempData["ThongBao"] = "Đã đặt lại mật khẩu. Bạn đăng nhập bằng mật khẩu mới.";
        return RedirectToAction("DangNhap");
    }

    /* ==================== ĐƯỜNG DẪN CŨ ==================== */

    /* /admin/dang-nhap từng là trang đăng nhập riêng của quản trị. Giữ lại để
       link cũ, bookmark và tài liệu đã in vẫn dùng được — nhưng chỉ chuyển về
       cửa đăng nhập duy nhất. */
    [HttpGet("/admin/dang-nhap")]
    [HttpPost("/admin/dang-nhap")]
    public IActionResult DangNhapAdmin(string? returnUrl = null)
        => LocalRedirect("/dang-nhap?ReturnUrl=" + Uri.EscapeDataString(returnUrl ?? "/admin"));

    /* ==================== KHÔNG CÓ QUYỀN ==================== */

    /// <summary>
    /// Đích của <c>AccessDeniedPath</c>: người ĐÃ đăng nhập nhưng vai trò không
    /// đủ quyền. Không đưa họ về trang đăng nhập (sẽ thành vòng lặp khó hiểu),
    /// mà báo rõ và mời quay lại khu phù hợp với vai trò hiện tại.
    /// </summary>
    [HttpGet("/khong-co-quyen")]
    public IActionResult KhongCoQuyen()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    /* ==================== ĐĂNG XUẤT ==================== */

    [HttpPost("/dang-xuat")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DangXuat()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["ThongBao"] = "Bạn đã đăng xuất.";
        return RedirectToAction("Index", "Home");
    }

    /* ------------------------------------------------------------------ */

    /// <summary>
    /// Chuyển tới <paramref name="returnUrl"/> nếu nó là đường dẫn nội bộ VÀ vai
    /// trò được phép vào; ngược lại về trang mặc định của vai trò.
    /// </summary>
    private IActionResult ChuyenTheoVaiTro(string vaiTro, string? returnUrl)
    {
        /* Url.IsLocalUrl chặn open-redirect (//evil.com, http://..., /\evil.com).
           DuocPhepToi chặn trường hợp khách hàng được đẩy vào /admin rồi ăn 403. */
        if (!string.IsNullOrEmpty(returnUrl)
            && Url.IsLocalUrl(returnUrl)
            && ChuyenHuongHelper.DuocPhepToi(vaiTro, returnUrl))
        {
            return Redirect(returnUrl);
        }

        return LocalRedirect(ChuyenHuongHelper.MacDinhTheoVaiTro(vaiTro));
    }

    private async Task DangNhapQuanTriAsync(string tenDangNhap)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "0"),
            new(ClaimTypes.Name, tenDangNhap),
            new(ClaimTypes.Role, VaiTro.QuanTri)
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims,
                CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = false });
    }

    private async Task DangNhapNhanVienAsync(NhanVien nv)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, nv.MaNhanVien.ToString()),
            new(ClaimTypes.Name, nv.HoTen),
            new(ClaimTypes.Role, VaiTro.SoatVe),
            new("TenDangNhap", nv.TenDangNhap)
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims,
                CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = false });
    }

    private async Task DangNhapCookieAsync(KhachHang khach, string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, khach.MaKhachHang.ToString()),
            new(ClaimTypes.Name, khach.HoTen),
            new(ClaimTypes.Role, role),
            new("SoDienThoai", khach.SoDienThoai)
        };

        if (!string.IsNullOrEmpty(khach.Email))
            claims.Add(new Claim(ClaimTypes.Email, khach.Email));

        if (!string.IsNullOrEmpty(khach.AnhDaiDien))
            claims.Add(new Claim("AnhDaiDien", khach.AnhDaiDien));

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims,
                CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true });
    }
}

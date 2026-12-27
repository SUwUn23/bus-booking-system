using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Controllers;

public sealed class KetQuaVm
{
    public KetQuaThanhToanVm KetQua { get; set; } = default!;
    public DatCho? Don { get; set; }
    public bool CoEmail { get; set; }

    /// <summary>
    /// Đơn đang chờ thanh toán và còn hạn giữ chỗ — trang kết quả thất bại dùng
    /// hai thông tin này để mời khách thử lại thay vì bắt tìm lại chuyến từ đầu.
    /// </summary>
    public int? MaDatCho { get; set; }
    public int? ConLaiPhut { get; set; }
}

[Route("thanh-toan")]
public class PaymentController : Controller
{
    private readonly IPaymentService _payment;
    private readonly AppDbContext _db;
    private readonly VnPayOptions _vnpay;
    private readonly EmailOptions _emailOpt;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<PaymentController> _log;

    public PaymentController(IPaymentService payment, AppDbContext db,
                             IOptions<VnPayOptions> vnpay, IOptions<EmailOptions> emailOpt,
                             IWebHostEnvironment env, ILogger<PaymentController> log)
    {
        _payment = payment;
        _db = db;
        _vnpay = vnpay.Value;
        _emailOpt = emailOpt.Value;
        _env = env;
        _log = log;
    }

    /* =====================================================================
       BƯỚC 1: TẠO URL THANH TOÁN
       ===================================================================== */
    [HttpPost("tao-url")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoUrl(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        var (ok, url, loi) = await _payment.TaoUrlThanhToanAsync(
            maDatCho, maKhachHang.Value, HttpContext.LayIp(), ct);

        if (!ok)
        {
            TempData["Loi"] = loi;
            return RedirectToAction("ThanhToan", "DatVe", new { maDatCho });
        }

        return Redirect(url!);
    }

    /* =====================================================================
       BƯỚC 2A: RETURN URL - trình duyệt quay về (chỉ để hiển thị)
       ===================================================================== */
    [HttpGet("vnpay-return")]
    public async Task<IActionResult> VnPayReturn(CancellationToken ct)
    {
        var query = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());
        var ketQua = await _payment.XuLyKetQuaVnPayAsync(query, ct, HttpContext.LayIp());
        return View("KetQua", await DungVmAsync(ketQua, ct));
    }

    /* =====================================================================
       BƯỚC 2B: IPN - VNPay gọi server-to-server. ĐÂY LÀ NGUỒN SỰ THẬT.
       ===================================================================== */
    [HttpGet("vnpay-ipn")]
    public async Task<IActionResult> VnPayIpn(CancellationToken ct)
    {
        var query = Request.Query.ToDictionary(k => k.Key, v => v.Value.ToString());

        if (!VnPayLibrary.ValidateSignature(query, _vnpay.HashSecret, out var loi))
        {
            _log.LogWarning("IPN sai chữ ký: {Loi}", loi);
            return Json(new { RspCode = "97", Message = "Invalid signature" });
        }

        var txnRef = query.GetValueOrDefault("vnp_TxnRef");
        if (string.IsNullOrEmpty(txnRef))
            return Json(new { RspCode = "99", Message = "Missing TxnRef" });

        var tt = await _db.ThanhToans.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaGiaoDich == txnRef, ct);

        if (tt is null)
            return Json(new { RspCode = "01", Message = "Order not found" });

        if (tt.TrangThai == 1)
            return Json(new { RspCode = "02", Message = "Order already confirmed" });

        var vnpAmount = long.TryParse(query.GetValueOrDefault("vnp_Amount"), out var a) ? a / 100 : -1;
        if (vnpAmount != (long)tt.SoTien)
            return Json(new { RspCode = "04", Message = "Invalid amount" });

        await _payment.XuLyKetQuaVnPayAsync(query, ct, HttpContext.LayIp());
        return Json(new { RspCode = "00", Message = "Confirm Success" });
    }

    /* =====================================================================
       CỔNG THANH TOÁN GIẢ LẬP — CHỈ dùng khi phát triển.
       Nếu để mở ở production, bất kỳ ai biết mã giao dịch đều có thể tự
       đánh dấu đơn là "đã thanh toán" mà không trả tiền.
       ===================================================================== */
    [HttpGet("gia-lap")]
    public async Task<IActionResult> GiaLap(string @ref, CancellationToken ct)
    {
        if (!_env.IsDevelopment()) return NotFound();

        var tt = await _db.ThanhToans.AsNoTracking()
            .Include(x => x.DatCho).ThenInclude(d => d.Chuyen).ThenInclude(c => c.Tuyen)
            .FirstOrDefaultAsync(x => x.MaGiaoDich == @ref, ct);

        if (tt is null) return NotFound("Không tìm thấy giao dịch.");
        return View(tt);
    }

    [HttpPost("gia-lap")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GiaLapXuLy(string @ref, string ketQua, CancellationToken ct)
    {
        if (!_env.IsDevelopment()) return NotFound();

        var thanhCong = ketQua == "success";
        var kq = await _payment.GiaLapAsync(@ref, thanhCong, ct, HttpContext.LayIp());
        return View("KetQua", await DungVmAsync(kq, ct));
    }

    /* =====================================================================
       XEM LẠI KẾT QUẢ
       ===================================================================== */
    [HttpGet("ket-qua/{maDatCho:int}")]
    [Authorize]
    public async Task<IActionResult> KetQua(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        var soHuu = await _db.DatChos.AsNoTracking()
            .AnyAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang.Value, ct);

        if (!soHuu) return Forbid();

        var kq = await _payment.KetQuaTheoDonAsync(maDatCho, ct);
        return View(await DungVmAsync(kq, ct, maDatCho));
    }

    /* Xem email đã sinh (chế độ demo chưa cấu hình SMTP).
       File này chứa thông tin khách, vé và mã QR -> BẮT BUỘC kiểm tra quyền
       sở hữu. Chỉ cần biết mã đơn không được phép đọc đơn của người khác. */
    [HttpGet("email/{maDon}")]
    [Authorize]
    public async Task<IActionResult> XemEmail(string maDon, CancellationToken ct)
    {
        if (maDon.Any(c => !char.IsLetterOrDigit(c) && c != '-')) return BadRequest();

        if (!User.IsInRole(VaiTro.QuanTri))
        {
            var maKhachHang = User.MaKhachHang();
            if (maKhachHang is null) return Forbid();

            var soHuu = await _db.DatChos.AsNoTracking()
                .AnyAsync(x => x.MaCode == maDon && x.MaKhachHang == maKhachHang.Value, ct);

            // 404 thay vì 403: không để lộ việc "mã đơn này có tồn tại"
            if (!soHuu) return NotFound();
        }

        var file = Path.Combine(_env.ContentRootPath, _emailOpt.ThuMucLuu, $"{maDon}.html");
        if (!System.IO.File.Exists(file)) return NotFound("Chưa có email cho đơn này.");

        return PhysicalFile(file, "text/html; charset=utf-8");
    }

    /* ------------------------------------------------------------------ */

    private async Task<KetQuaVm> DungVmAsync(KetQuaThanhToanVm kq, CancellationToken ct,
                                             int? maDatCho = null)
    {
        DatCho? don = null;

        if (!string.IsNullOrEmpty(kq.MaDon))
        {
            don = await _db.DatChos.AsNoTracking()
                .Include(x => x.KhachHang)
                .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
                .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
                .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
                .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
                .FirstOrDefaultAsync(x => x.MaCode == kq.MaDon, ct);
        }

        /* Thanh toán thất bại thường không có MaDon, nên nạp đơn theo maDatCho để
           biết còn hạn giữ chỗ hay không. */
        if (don is null && maDatCho is not null)
        {
            don = await _db.DatChos.AsNoTracking()
                .Include(x => x.KhachHang)
                .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
                .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
                .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
                .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
                .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho.Value, ct);
        }

        var coEmail = don is not null && System.IO.File.Exists(
            Path.Combine(_env.ContentRootPath, _emailOpt.ThuMucLuu, $"{don.MaCode}.html"));

        var conLai = don?.HetHanThanhToan is { } han && han > MuiGio.Now
            ? (int?)Math.Max(1, Math.Ceiling((han - MuiGio.Now).TotalMinutes))
            : null;

        return new KetQuaVm
        {
            KetQua = kq,
            Don = don,
            CoEmail = coEmail,
            MaDatCho = don?.MaDatCho ?? maDatCho,
            ConLaiPhut = conLai
        };
    }
}

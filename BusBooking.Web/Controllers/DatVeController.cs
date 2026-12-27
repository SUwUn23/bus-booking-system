using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Controllers;

/// <summary>
/// Toàn bộ luồng đặt vé yêu cầu đăng nhập.
/// Mã khách hàng LUÔN lấy từ cookie đăng nhập, không bao giờ lấy từ dữ liệu client gửi lên
/// — nếu lấy từ client thì người dùng chỉ cần sửa request là đặt vé dưới danh nghĩa người khác.
/// </summary>
[Authorize]
[Route("dat-ve")]
public class DatVeController : Controller
{
    private readonly IBookingService _booking;
    private readonly IPaymentService _payment;
    private readonly IDiemThuongService _diem;
    private readonly AppDbContext _db;

    public DatVeController(IBookingService booking, IPaymentService payment,
                           IDiemThuongService diem, AppDbContext db)
    {
        _booking = booking;
        _payment = payment;
        _diem = diem;
        _db = db;
    }

    /* POST /dat-ve/giu-cho  (fetch JSON từ sơ đồ ghế) */
    [HttpPost("giu-cho")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GiuCho([FromBody] GiuChoRequest req, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();

        if (maKhachHang is null)
            return Unauthorized(new { thanhCong = false, thongBao = "Vui lòng đăng nhập để đặt vé." });

        if (req is null || req.DanhSachMaGhe is null || req.DanhSachMaGhe.Length == 0)
            return BadRequest(new { thanhCong = false, thongBao = "Chưa chọn ghế." });

        var ketQua = await _booking.DatVeAsync(maKhachHang.Value, req, ct);

        return Ok(new
        {
            ketQua.ThanhCong,
            ketQua.MaDon,
            ketQua.TongTien,
            ketQua.ThongBao,
            ketQua.MaDatCho
        });
    }

    /* GET /dat-ve/thanh-toan/{id} */
    [HttpGet("thanh-toan/{maDatCho:int}")]
    public async Task<IActionResult> ThanhToan(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .Include(x => x.MaGiamGiaNavigation)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null) return NotFound();

        // Không cho xem đơn của người khác
        if (don.MaKhachHang != maKhachHang.Value)
        {
            TempData["Loi"] = "Bạn không có quyền truy cập đơn hàng này.";
            return RedirectToAction(nameof(TraCuu));
        }

        if (don.TrangThai != 0)
            return RedirectToAction("KetQua", "Payment", new { maDatCho });

        ViewBag.MaKhaDung = await _diem.MaKhaDungAsync(maKhachHang.Value, ct);
        ViewBag.TongGoc = don.TongTien + don.SoTienGiam;

        /* Có được chọn "thanh toán khi lên xe" không — chỉ để HIỂN THỊ nút.
           Kiểm tra thật vẫn nằm trong BookingService.ChonThuTaiXeAsync. */
        var (duocTraTaiXe, lyDoKhong) = await KiemTraDuocTraTaiXeAsync(don, maKhachHang.Value, ct);
        ViewBag.DuocTraTaiXe = duocTraTaiXe;
        ViewBag.LyDoKhongTraTaiXe = lyDoKhong;

        return View(don);
    }

    /// <summary>
    /// Điều kiện hiển thị nút "Thanh toán khi lên xe" (kiểm tra lại ở tầng service
    /// trước khi ghi). Giữ đồng bộ với <c>BookingService.ChonThuTaiXeAsync</c>.
    /// </summary>
    private async Task<(bool Duoc, string? LyDo)> KiemTraDuocTraTaiXeAsync(
        DatCho don, int maKhachHang, CancellationToken ct)
    {
        /* Hết hạn giữ chỗ thì không hiện lựa chọn trả tại xe.
           Phải kiểm tra ở đây vì đồng hồ trên giao diện có thể đã về 00:00 trong
           khi job dọn ghế (30 giây/lần) chưa kịp đổi TrangThai của đơn. */
        if (don.HetHanThanhToan is null || don.HetHanThanhToan <= MuiGio.Now)
            return (false, "Thời gian giữ chỗ đã hết. Vui lòng tìm chuyến và đặt lại.");

        if (don.SoLuongVe > 4)
            return (false, "Đơn trên 4 ghế phải thanh toán trực tuyến.");

        var khoiHanh = don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh);
        if (khoiHanh.AddMinutes(-60) < MuiGio.Now)
            return (false, "Chuyến sắp khởi hành (dưới 60 phút) nên cần thanh toán trực tuyến.");

        var khach = await _db.KhachHangs.AsNoTracking()
            .Where(x => x.MaKhachHang == maKhachHang)
            .Select(x => new { x.SoLanKhongDen })
            .FirstOrDefaultAsync(ct);

        if (khach is { SoLanKhongDen: >= 2 })
            return (false, "Tài khoản đã 2 lần đặt vé rồi không đến nên tạm chỉ được trả online.");

        var soDonTaiXe = await _db.DatChos.AsNoTracking()
            .CountAsync(x => x.MaKhachHang == maKhachHang
                             && x.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                             && x.TrangThai == TrangThaiDon.ChoThuTaiXe, ct);

        if (soDonTaiXe >= 2)
            return (false, $"Bạn đang có {soDonTaiXe} đơn trả tiền tại xe chưa đi (tối đa 2).");

        return (true, null);
    }

    /* POST /dat-ve/thanh-toan/{id}/tra-tai-xe — chọn trả tiền mặt khi lên xe */
    [HttpPost("thanh-toan/{maDatCho:int}/tra-tai-xe")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TraTaiXe(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        var kq = await _booking.ChonThuTaiXeAsync(maDatCho, maKhachHang.Value, ct);

        if (!kq.Ok)
        {
            TempData["Loi"] = kq.ThongDiep;
            return RedirectToAction(nameof(ThanhToan), new { maDatCho });
        }

        // Vé hợp lệ ngay -> gửi email kèm QR và ghi chú "chưa thanh toán"
        await _payment.GuiEmailVeAsync(maDatCho, ct);

        TempData["ThongBao"] = kq.ThongDiep;
        return RedirectToAction("KetQua", "Payment", new { maDatCho });
    }

    /* POST /dat-ve/thanh-toan/{id}/ap-dung-ma — áp mã giảm giá */
    [HttpPost("thanh-toan/{maDatCho:int}/ap-dung-ma")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApDungMa(int maDatCho, [FromBody] ApDungMaRequest req,
                                              CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return Unauthorized(new { ok = false, thongBao = "Vui lòng đăng nhập." });

        var kq = await _diem.ApDungAsync(maDatCho, req.MaCode ?? "", maKhachHang.Value, ct);

        return Ok(new
        {
            ok = kq.Ok,
            thongBao = kq.ThongBao,
            soTienGiam = kq.SoTienGiam,
            tongSauGiam = kq.TongSauGiam,
            maCode = kq.MaCode
        });
    }

    /* POST /dat-ve/thanh-toan/{id}/bo-ma */
    [HttpPost("thanh-toan/{maDatCho:int}/bo-ma")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BoMa(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return Unauthorized(new { ok = false, thongBao = "Vui lòng đăng nhập." });

        var kq = await _diem.BoMaAsync(maDatCho, maKhachHang.Value, ct);

        return Ok(new
        {
            ok = kq.Ok,
            thongBao = kq.ThongBao,
            soTienGiam = 0m,
            tongSauGiam = kq.TongSauGiam
        });
    }

    /* GET /dat-ve/huy/{id} — trang xác nhận, hiện số tiền sẽ được hoàn */
    [HttpGet("huy/{maDatCho:int}")]
    public async Task<IActionResult> Huy(int maDatCho, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null)
            return RedirectToAction("DangNhap", "TaiKhoan", new { returnUrl = $"/dat-ve/huy/{maDatCho}" });

        var chiTiet = await _booking.XemTruocHuyAsync(maDatCho, maKhachHang.Value, ct);
        if (chiTiet is null)
        {
            TempData["Loi"] = "Không tìm thấy đơn hàng của bạn.";
            return Redirect("/tai-khoan?tab=don-hang");
        }

        return View(chiTiet);
    }

    /* POST /dat-ve/huy/{id} */
    [HttpPost("huy/{maDatCho:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(int maDatCho, string? lyDo, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        var kq = await _booking.HuyDonAsync(maDatCho, maKhachHang.Value, lyDo, ct);

        var thongDiep = kq.ThongDiep;

        // Đơn đã thu tiền -> gọi cổng hoàn tiền ngay. Hủy đơn vẫn giữ nguyên
        // kể cả khi cổng lỗi; khi đó tiền chờ xử lý thủ công và khách được báo.
        if (kq.Ok && kq.CanHoanTien)
        {
            var hoan = await _payment.HoanTienAsync(maDatCho, HttpContext.LayIp(), ct);

            thongDiep = hoan.Ok
                ? $"{kq.ThongDiep} Cổng thanh toán đã xác nhận hoàn tiền."
                : $"{kq.ThongDiep} Tuy nhiên cổng thanh toán chưa xác nhận hoàn tiền " +
                  $"({hoan.ThongDiep}). Bộ phận hỗ trợ sẽ xử lý trong 3–5 ngày làm việc.";
        }

        TempData[kq.Ok ? "ThongBao" : "Loi"] = thongDiep;

        return Redirect("/tai-khoan?tab=don-hang&trangThai=da-huy");
    }

    /* GET /dat-ve/tra-cuu — đã gộp vào khu tài khoản, chuyển hướng để chỉ còn một nơi */
    [HttpGet("tra-cuu")]
    public IActionResult TraCuu()
        => Redirect("/tai-khoan?tab=don-hang");

    /* POST /dat-ve/tra-cuu - lọc theo mã đơn, vẫn trong phạm vi đơn của chính mình */
    [HttpPost("tra-cuu")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TraCuu(TraCuuVm vm, CancellationToken ct)
    {
        var maKhachHang = User.MaKhachHang();
        if (maKhachHang is null) return RedirectToAction("DangNhap", "TaiKhoan");

        vm.KetQua = await LayDonAsync(maKhachHang.Value, vm.TuKhoa?.Trim(), ct);
        vm.DaTimKiem = true;

        return View(vm);
    }

    private async Task<List<DatCho>> LayDonAsync(int maKhachHang, string? tuKhoa, CancellationToken ct)
    {
        var q = _db.DatChos.AsNoTracking()
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .Where(x => x.MaKhachHang == maKhachHang);   // chốt phạm vi dữ liệu

        if (!string.IsNullOrEmpty(tuKhoa))
            q = q.Where(x => x.MaCode.Contains(tuKhoa));

        return await q.OrderByDescending(x => x.NgayTao).Take(50).ToListAsync(ct);
    }
}

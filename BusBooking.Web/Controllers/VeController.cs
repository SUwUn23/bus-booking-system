using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Controllers;

public sealed class XacThucVeVm
{
    public bool HopLe { get; set; }
    public string ThongBao { get; set; } = "";
    public Ve? Ve { get; set; }

    /// <summary>Toàn bộ vé của đơn — một QR đại diện cho cả nhóm.</summary>
    public List<Ve> DsVe { get; set; } = new();

    /// <summary>Số vé còn hiệu lực (chưa soát) — quyết định có hiện nút soát vé.</summary>
    public int SoVeChuaSoat { get; set; }

    /// <summary>Đơn trả tiền tại xe và chưa thu: số tiền nhân viên phải thu.</summary>
    public bool ChuaThuTien { get; set; }
    public decimal SoTienCanThu { get; set; }

    /// <summary>
    /// Vé VỪA được soát/thu tiền trong hành động ngay trước đó.
    ///
    /// <para>
    /// Sau khi thu tiền và cho lên xe, vé chuyển sang "đã dùng" — nếu trang chỉ
    /// đọc trạng thái vé thì sẽ hiện "KHÔNG HỢP LỆ: vé đã được sử dụng trước đó",
    /// khiến nhân viên tưởng thao tác thất bại. Cờ này cho phép hiển thị trạng
    /// thái "ĐÃ SOÁT VÉ" màu xanh thay vì màn đỏ.
    /// </para>
    /// </summary>
    public bool DaSoatXong { get; set; }

    public string TenKhachHang { get; set; } = "";
    public string TenTuyen { get; set; } = "";
    public string DiemDi { get; set; } = "";
    public string DiemDen { get; set; } = "";
    public string SoGhe { get; set; } = "";
    public string LoaiXe { get; set; } = "";
    public string BienSo { get; set; } = "";
}

[Route("ve")]
public class VeController : Controller
{
    private readonly AppDbContext _db;
    private readonly EmailOptions _emailOpt;
    private readonly QrCodeService _qr;
    private readonly IDiemThuongService _diem;
    private readonly IBookingService _booking;
    private readonly IAuditService _audit;

    public VeController(AppDbContext db, IOptions<EmailOptions> emailOpt, QrCodeService qr,
                        IDiemThuongService diem, IBookingService booking, IAuditService audit)
    {
        _db = db;
        _emailOpt = emailOpt.Value;
        _qr = qr;
        _diem = diem;
        _booking = booking;
        _audit = audit;
    }

    /* GET /ve/qr/{maVeDienTu} - ảnh QR hiển thị trên trang kết quả */
    [HttpGet("qr/{maVeDienTu:guid}")]
    public async Task<IActionResult> Qr(Guid maVeDienTu, CancellationToken ct)
    {
        var ve = await _db.Ves.AsNoTracking()
            .Include(v => v.DatCho)
            .FirstOrDefaultAsync(v => v.MaVeDienTu == maVeDienTu, ct);

        if (ve is null) return NotFound();

        var payload = _qr.TaoPayloadVe(ve.MaVeDienTu, ve.DatCho.MaCode,
                                       _emailOpt.PublicUrl, _emailOpt.QrSigningKey);

        return File(_qr.TaoPng(payload), "image/png");
    }

    /* GET /ve/xac-thuc/{guid:N}.{maDon}?sig=...  - đích của mã QR */
    [HttpGet("xac-thuc/{raw}")]
    public async Task<IActionResult> XacThuc(string raw, string? sig, CancellationToken ct)
    {
        var vm = new XacThucVeVm();

        /* Cờ một lần do hành động soát/thu tiền vừa đặt (TempData có chữ ký máy chủ,
           không sửa được từ URL). Đọc ở đây là tiêu thụ luôn. */
        var vuaThaoTac = TempData["VuaThaoTac"] is not null;

        if (!QrCodeService.KiemTraChuKy(raw, sig ?? "", _emailOpt.QrSigningKey))
        {
            vm.HopLe = false;
            vm.ThongBao = "Mã QR không hợp lệ hoặc đã bị chỉnh sửa.";
            return View(vm);
        }

        var phan = raw.Split('.');
        if (phan.Length != 2 || !Guid.TryParseExact(phan[0], "N", out var maVeDienTu))
        {
            vm.HopLe = false;
            vm.ThongBao = "Nội dung mã QR không đúng định dạng.";
            return View(vm);
        }

        var ve = await _db.Ves.AsNoTracking()
            .Include(v => v.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(v => v.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(v => v.Chuyen).ThenInclude(c => c.Xe)
            .Include(v => v.Ghe)
            .Include(v => v.DatCho).ThenInclude(d => d.KhachHang)
            .FirstOrDefaultAsync(v => v.MaVeDienTu == maVeDienTu, ct);

        if (ve is null)
        {
            vm.HopLe = false;
            vm.ThongBao = "Không tìm thấy vé trong hệ thống.";
            return View(vm);
        }

        /* Một đơn có thể gồm nhiều ghế nhưng email chỉ in MỘT mã QR cho cả nhóm.
           Vì vậy QR đại diện cho ĐƠN: trang này phải hiển thị đủ mọi ghế của đơn
           và soát cả đơn trong một lượt, nếu không vé thứ 2 trở đi sẽ không bao
           giờ được đánh dấu sử dụng. */
        var dsVe = await _db.Ves.AsNoTracking()
            .Where(v => v.MaDatCho == ve.MaDatCho)
            .Include(v => v.Ghe)
            .OrderBy(v => v.Ghe.ViTri)
            .ToListAsync(ct);

        vm.Ve = ve;
        vm.DsVe = dsVe;
        vm.TenKhachHang = CheTen(ve.DatCho.KhachHang.HoTen);
        vm.TenTuyen = ve.Chuyen.Tuyen.TenTuyen;
        vm.DiemDi = ve.Chuyen.Tuyen.BenDi.TenBen;
        vm.DiemDen = ve.Chuyen.Tuyen.BenDen.TenBen;
        vm.SoGhe = string.Join(", ", dsVe.Select(v => v.Ghe.SoGhe));
        vm.LoaiXe = ve.Chuyen.Xe.LoaiXe;
        vm.BienSo = ve.Chuyen.Xe.BienSo;

        var tongVe = dsVe.Count;
        var chuaSoat = dsVe.Count(v => v.TrangThai == 1);
        var daDung = dsVe.Count(v => v.TrangThai == 2);
        var daHuy = dsVe.Count(v => v.TrangThai == 3);
        var chuaTraTien = dsVe.Count(v => v.TrangThai == 0);

        /* Đơn trả tiền tại xe: vé đã hợp lệ nhưng tiền CHƯA được thu.
           Nhân viên phải thấy rõ số tiền cần thu trước khi cho lên xe. */
        vm.ChuaThuTien = ve.DatCho.TrangThai == TrangThaiDon.ChoThuTaiXe;
        vm.SoVeChuaSoat = chuaSoat;

        /* Vừa bấm "Soát vé" / "Đã thu tiền và cho lên xe" xong: vé đã dùng là kết
           quả ĐÚNG, không phải lỗi. Hiển thị "ĐÃ SOÁT VÉ" thay vì màn đỏ
           "Không hợp lệ — vé đã được sử dụng trước đó". */
        if (vuaThaoTac && !vm.ChuaThuTien && chuaSoat == 0 && daDung > 0)
        {
            vm.DaSoatXong = true;
            vm.HopLe = true;
            vm.ThongBao = "Vé đã được soát. Cho hành khách lên xe.";
            return View(vm);
        }

        if (vm.ChuaThuTien)
        {
            vm.SoTienCanThu = ve.DatCho.TongTien;
            vm.HopLe = chuaSoat > 0;
            vm.ThongBao = chuaSoat > 0
                ? $"CHƯA THU TIỀN: {ve.DatCho.TongTien:N0}đ — thu tiền rồi mới cho lên xe."
                : "Vé đã được sử dụng trước đó.";
            return View(vm);
        }

        vm.HopLe = tongVe > 0 && chuaTraTien == 0 && chuaSoat == tongVe;

        if (tongVe == 0)
            vm.ThongBao = "Đơn không có vé nào.";
        else if (chuaTraTien > 0)
            vm.ThongBao = "Vé chưa được thanh toán.";
        else if (chuaSoat == tongVe)
            vm.ThongBao = "Vé hợp lệ. Cho phép hành khách lên xe.";
        else if (chuaSoat > 0 && daDung > 0)
            vm.ThongBao = $"Đã soát {daDung}/{tongVe} vé của đơn này.";
        else if (chuaSoat > 0)
            vm.ThongBao = "Một phần vé của đơn đã bị hủy.";
        else if (daDung > 0)
            vm.ThongBao = "Vé đã được sử dụng trước đó.";
        else
            vm.ThongBao = "Vé đã bị hủy.";

        return View(vm);
    }

    /* POST /ve/{id}/soat - nhân viên đánh dấu vé đã sử dụng */
    [HttpPost("{maVe:long}/soat")]
    [Authorize(Roles = VaiTro.SoatVeHoacQuanTri)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SoatVe(long maVe, string raw, string? sig, CancellationToken ct)
    {
        /* 1. QR phải đúng chữ ký và phải TRÙNG với vé đang thao tác.
              Nếu không kiểm tra, người dùng có thể gửi maVe của vé khác kèm QR hợp lệ
              của mình để soát vé chưa thanh toán. */
        var maDonTuQr = QrCodeService.MaVeTuPayload(raw, sig ?? "", _emailOpt.QrSigningKey);

        var ve = await _db.Ves.AsNoTracking()
            .Include(v => v.Chuyen)
            .FirstOrDefaultAsync(v => v.MaVe == maVe, ct);

        if (ve is null || maDonTuQr != ve.MaVeDienTu)
        {
            TempData["Loi"] = "Mã QR không khớp với vé cần soát.";
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        /* 2. Chỉ soát vé của chuyến hôm nay — soát vé ngày khác là dấu hiệu vé bị dùng lại
              hoặc nhân viên chọn nhầm chuyến. */
        var homNay = DateOnly.FromDateTime(MuiGio.Now);
        if (ve.Chuyen.NgayDi != homNay)
        {
            TempData["Loi"] = $"Vé thuộc chuyến {ve.Chuyen.NgayDi:dd/MM/yyyy}, không phải hôm nay.";
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        /* 2b. Đơn trả tiền tại xe mà chưa thu thì KHÔNG được soát vé — nếu cho qua,
              khách lên xe mà nhà xe không thu được đồng nào. */
        var donCuaVe = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == ve.MaDatCho, ct);

        if (donCuaVe is { TrangThai: TrangThaiDon.ChoThuTaiXe })
        {
            TempData["Loi"] =
                $"Đơn {donCuaVe.MaCode} CHƯA THU TIỀN ({donCuaVe.TongTien:N0}đ). " +
                "Hãy bấm \"Đã thu tiền và cho lên xe\".";
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        /* 3. Soát CẢ ĐƠN trong một câu UPDATE nguyên tử: email chỉ in một QR cho
              nhóm nên một lượt quét phải đánh dấu mọi vé còn hiệu lực. Hai lượt
              quét đồng thời chỉ một lượt thắng -> không cộng điểm hai lần. */
        var soVe = await _db.Ves
            .Where(v => v.MaDatCho == ve.MaDatCho && v.TrangThai == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(v => v.TrangThai, (byte)2)
                .SetProperty(v => v.NgaySuDung, MuiGio.Now), ct);

        if (soVe == 0)
        {
            TempData["Loi"] = "Vé đã được soát trước đó hoặc chưa thanh toán.";
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        // Mỗi đơn/chuyến hoàn thành được cộng 10 điểm (chỉ cộng 1 lần)
        var diem = await _diem.CongDiemChuyenAsync(ve.MaDatCho, ct);

        TempData["ThongBao"] = diem > 0
            ? $"Đã soát {soVe} vé. +{diem} điểm thưởng cho khách."
            : $"Đã soát {soVe} vé.";

        // Đánh dấu để trang xác thực hiểu "vé đã dùng là do vừa soát", không phải lỗi
        TempData["VuaThaoTac"] = "soat";

        return RedirectToAction(nameof(XacThuc), new { raw, sig });
    }

    /// <summary>
    /// POST /ve/{id}/thu-tien — nhân viên xác nhận ĐÃ THU TIỀN MẶT rồi cho lên xe.
    /// Gồm hai việc trong một lần bấm: ghi nhận tiền (TrangThai 4 → 1) và soát vé.
    /// </summary>
    [HttpPost("{maVe:long}/thu-tien")]
    [Authorize(Roles = VaiTro.SoatVeHoacQuanTri)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ThuTienTaiXe(long maVe, string raw, string? sig,
                                                  CancellationToken ct)
    {
        var maVeTuQr = QrCodeService.MaVeTuPayload(raw, sig ?? "", _emailOpt.QrSigningKey);

        var ve = await _db.Ves.AsNoTracking()
            .Include(v => v.Chuyen)
            .FirstOrDefaultAsync(v => v.MaVe == maVe, ct);

        if (ve is null || maVeTuQr != ve.MaVeDienTu)
        {
            TempData["Loi"] = "Mã QR không khớp với vé cần thu tiền.";
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        if (ve.Chuyen.NgayDi != DateOnly.FromDateTime(MuiGio.Now))
        {
            TempData["Loi"] = $"Vé thuộc chuyến {ve.Chuyen.NgayDi:dd/MM/yyyy}, không phải hôm nay.";
            return RedirectToAction("XacThuc", new { raw, sig });
        }

        var nguoiThu = User.Identity?.Name ?? "admin";
        var kq = await _booking.ThuTienTaiXeAsync(ve.MaDatCho, nguoiThu, ct);

        if (!kq.Ok)
        {
            TempData["Loi"] = kq.ThongDiep;
            return RedirectToAction(nameof(XacThuc), new { raw, sig });
        }

        await _audit.GhiAsync("ThuTienTaiXe", $"DatCho:{ve.MaDatCho}",
            $"{kq.MaDon} · {kq.SoTien:N0}đ · thu bởi {nguoiThu}", ct);

        // Cho lên xe luôn: đánh dấu mọi vé còn hiệu lực của đơn là đã sử dụng
        var soVe = await _db.Ves
            .Where(v => v.MaDatCho == ve.MaDatCho && v.TrangThai == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(v => v.TrangThai, (byte)2)
                .SetProperty(v => v.NgaySuDung, MuiGio.Now), ct);

        var diem = await _diem.CongDiemChuyenAsync(ve.MaDatCho, ct);

        TempData["ThongBao"] = $"Đã thu {kq.SoTien:N0}đ của đơn {kq.MaDon} và soát {soVe} vé." +
                               (diem > 0 ? $" +{diem} điểm thưởng cho khách." : "");

        // Đánh dấu để trang xác thực hiểu "vé đã dùng là do vừa thu tiền + soát"
        TempData["VuaThaoTac"] = "thu-tien";

        return RedirectToAction(nameof(XacThuc), new { raw, sig });
    }

    /// <summary>
    /// Che tên khách trên trang tra cứu công khai: URL /ve/xac-thuc/... có thể bị
    /// chia sẻ/lọt ra ngoài, không nên để lộ họ tên đầy đủ của khách.
    /// "Nguyễn Văn An" -> "Nguyễn V*** A***".
    /// </summary>
    private static string CheTen(string? hoTen) => HoTenHelper.Che(hoTen);
}

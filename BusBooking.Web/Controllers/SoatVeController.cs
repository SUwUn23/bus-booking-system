using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BusBooking.Web.Controllers;

/// <summary>Một đơn còn phải thu tiền mặt trong ngày, hiện trên bảng điều khiển soát vé.</summary>
public sealed record DonChoThuDto(int MaDatCho, string MaCode, string TenTuyen,
                                  TimeOnly Gio, string SoGhe, decimal TongTien,
                                  string UrlQr);

/// <summary>Một vé vừa được soát trong hôm nay — để nhân viên đối chiếu nhanh.</summary>
public sealed record VeVuaSoatDto(string MaCode, string TenTuyen, string SoGhe,
                                  TimeOnly GioKhoiHanh, DateTime ThoiDiem, string TenKhach);

/// <summary>
/// Khu vực của NHÂN VIÊN SOÁT VÉ — tách hẳn khỏi /admin.
///
/// <para>
/// Nhân viên chỉ cần: đăng nhập, đọc mã QR, thu tiền mặt, soát vé. Không thấy
/// danh mục, giá, báo cáo doanh thu hay chức năng hoàn tiền.
/// </para>
///
/// <para>
/// Quầy vé <b>không có máy quét cầm tay</b>, nên đầu vào chính là ẢNH mã QR:
/// nhân viên dán (Ctrl+V) ảnh chụp màn hình vé, kéo–thả tệp, hoặc chọn ảnh.
/// Ảnh được giải mã trên máy chủ bằng <see cref="QrDecodeService"/>.
/// </para>
/// </summary>
[Route("soat-ve")]
public class SoatVeController : Controller
{
    private readonly INhanVienService _nhanVien;
    private readonly AppDbContext _db;
    private readonly QrCodeService _qr;
    private readonly QrDecodeService _qrDoc;
    private readonly EmailOptions _emailOpt;
    private readonly ILogger<SoatVeController> _log;

    /// <summary>Ảnh lớn hơn 10 MB gần như chắc chắn không phải ảnh chụp vé.</summary>
    private const long KichThuocAnhToiDa = 10L * 1024 * 1024;

    public SoatVeController(INhanVienService nhanVien, AppDbContext db, QrCodeService qr,
                            QrDecodeService qrDoc, IOptions<EmailOptions> emailOpt,
                            ILogger<SoatVeController> log)
    {
        _nhanVien = nhanVien;
        _db = db;
        _qr = qr;
        _qrDoc = qrDoc;
        _emailOpt = emailOpt.Value;
        _log = log;
    }

    /* ==================== ĐƯỜNG DẪN CŨ ==================== */

    /* /soat-ve/dang-nhap từng là trang đăng nhập riêng của nhân viên. Giữ lại để
       link cũ và bookmark vẫn dùng được, nhưng chỉ chuyển về cửa đăng nhập
       duy nhất ở /dang-nhap. */
    [HttpGet("dang-nhap")]
    [HttpPost("dang-nhap")]
    public IActionResult DangNhap(string? returnUrl = null)
        => LocalRedirect("/dang-nhap?ReturnUrl=" + Uri.EscapeDataString(returnUrl ?? "/soat-ve"));

    /* ==================== BẢNG ĐIỀU KHIỂN ==================== */

    [HttpGet("")]
    [Authorize(Roles = VaiTro.SoatVeHoacQuanTri)]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var homNay = MuiGio.HomNay;
        var tuNgay = homNay.ToDateTime(TimeOnly.MinValue);
        var denNgay = homNay.AddDays(1).ToDateTime(TimeOnly.MinValue);

        /* Đơn trả tiền tại xe của các chuyến HÔM NAY mà chưa thu.
           Có danh sách này thì nhân viên không phải chờ khách đưa QR mới biết
           ai còn nợ tiền. */
        var choThu = await _db.DatChos.AsNoTracking()
            .Where(d => d.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                        && d.TrangThai == TrangThaiDon.ChoThuTaiXe
                        && d.Chuyen.NgayDi == homNay)
            .Select(d => new
            {
                d.MaDatCho,
                d.MaCode,
                d.TongTien,
                TenTuyen = d.Chuyen.Tuyen.TenTuyen,
                Gio = d.Chuyen.GioKhoiHanh,
                Ghe = d.DsVe.OrderBy(v => v.Ghe.ViTri).Select(v => v.Ghe.SoGhe).ToList(),
                MaVeDienTu = d.DsVe.OrderBy(v => v.Ghe.ViTri).Select(v => v.MaVeDienTu).FirstOrDefault()
            })
            .OrderBy(x => x.Gio)
            .ToListAsync(ct);

        ViewBag.ChoThu = choThu
            .Where(x => x.MaVeDienTu != Guid.Empty)
            .Select(x => new DonChoThuDto(
                x.MaDatCho, x.MaCode, x.TenTuyen, x.Gio,
                string.Join(", ", x.Ghe), x.TongTien,
                _qr.TaoPayloadVe(x.MaVeDienTu, x.MaCode,
                    _emailOpt.PublicUrl, _emailOpt.QrSigningKey)))
            .ToList();

        // Tiền mặt chính nhân viên này đã thu hôm nay
        var ten = User.Identity?.Name ?? "";
        ViewBag.DaThuHomNay = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.PhuongThuc == "TAIXE" && t.TrangThai == 1
                        && t.ThoiGianTT >= tuNgay && t.ThoiGianTT < denNgay
                        && t.DatCho.NguoiThuTien == ten)
            .SumAsync(t => (decimal?)t.SoTien, ct) ?? 0m;

        ViewBag.SoVeDaSoat = await _db.Ves.AsNoTracking()
            .CountAsync(v => v.TrangThai == 2 && v.NgaySuDung >= tuNgay
                             && v.NgaySuDung < denNgay, ct);

        /* 8 vé soát gần nhất trong ngày: nhân viên nhìn lại được mình vừa soát
           những ghế nào mà không phải mở từng đơn. */
        var vuaSoat = await _db.Ves.AsNoTracking()
            .Where(v => v.TrangThai == 2 && v.NgaySuDung >= tuNgay && v.NgaySuDung < denNgay)
            .OrderByDescending(v => v.NgaySuDung)
            .Take(8)
            .Select(v => new
            {
                v.NgaySuDung,
                v.DatCho.MaCode,
                TenKhach = v.DatCho.KhachHang.HoTen,
                TenTuyen = v.Chuyen.Tuyen.TenTuyen,
                Gio = v.Chuyen.GioKhoiHanh,
                v.Ghe.SoGhe
            })
            .ToListAsync(ct);

        ViewBag.VuaSoat = vuaSoat
            .Select(x => new VeVuaSoatDto(
                x.MaCode, x.TenTuyen, x.SoGhe, x.Gio,
                x.NgaySuDung ?? DateTime.MinValue, HoTenHelper.Che(x.TenKhach)))
            .ToList();

        return View();
    }

    /* ==================== ĐỌC MÃ QR TỪ ẢNH ==================== */

    /// <summary>
    /// Nhận ẢNH chứa mã QR (dán clipboard / kéo–thả / chọn tệp), giải mã trên
    /// máy chủ rồi chuyển thẳng tới trang xác thực vé.
    ///
    /// <para>
    /// Đây là đường vào chính của quầy vé vì không có máy quét cầm tay.
    /// </para>
    /// </summary>
    [HttpPost("quet-anh")]
    [Authorize(Roles = VaiTro.SoatVeHoacQuanTri)]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(KichThuocAnhToiDa)]
    [RequestFormLimits(MultipartBodyLengthLimit = KichThuocAnhToiDa)]
    public async Task<IActionResult> QuetAnh(IFormFile? anh, CancellationToken ct)
    {
        if (anh is null || anh.Length == 0)
        {
            TempData["Loi"] = "Chưa nhận được ảnh. Hãy dán (Ctrl+V), kéo–thả hoặc bấm để chọn ảnh chứa mã QR.";
            return RedirectToAction(nameof(Index));
        }

        if (anh.Length > KichThuocAnhToiDa)
        {
            TempData["Loi"] = "Ảnh quá lớn (tối đa 10 MB). Hãy chụp lại hoặc cắt bớt phần thừa.";
            return RedirectToAction(nameof(Index));
        }

        var loai = anh.ContentType ?? "";
        if (!loai.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Loi"] = "Tệp vừa chọn không phải ảnh. Chỉ nhận PNG, JPG, WEBP…";
            return RedirectToAction(nameof(Index));
        }

        byte[] bytes;
        await using (var ms = new MemoryStream())
        {
            await anh.CopyToAsync(ms, ct);
            bytes = ms.ToArray();
        }

        string? noiDung;
        try
        {
            noiDung = _qrDoc.DocTuAnh(bytes);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Không giải mã được QR từ ảnh ({KichThuoc} byte)", bytes.Length);
            noiDung = null;
        }

        if (string.IsNullOrWhiteSpace(noiDung))
        {
            TempData["Loi"] = "Không tìm thấy mã QR trong ảnh. Mẹo: chụp thẳng, đủ 4 góc mã, tránh lóa màn hình.";
            return RedirectToAction(nameof(Index));
        }

        return await ChuyenToiVeAsync(noiDung, ct);
    }

    /* ==================== NHẬP TAY ==================== */

    /// <summary>
    /// Nhân viên dán link vé, nội dung "raw|sig", hoặc gõ mã đơn (BK…) khi ảnh
    /// không đọc được. Chấp nhận cả URL đầy đủ và dạng "raw|sig".
    /// </summary>
    [HttpPost("mo-qr")]
    [Authorize(Roles = VaiTro.SoatVeHoacQuanTri)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoQr(string? noiDung, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(noiDung))
        {
            TempData["Loi"] = "Vui lòng nhập nội dung mã QR hoặc mã đơn.";
            return RedirectToAction(nameof(Index));
        }

        return await ChuyenToiVeAsync(noiDung, ct);
    }

    /* ==================== DÙNG CHUNG ==================== */

    /// <summary>
    /// Biến nội dung đọc được (URL vé, "raw|sig", mã đơn BK…, GUID vé) thành
    /// chuyển hướng tới trang xác thực. Trả về Index kèm thông báo lỗi nếu
    /// không nhận diện được.
    /// </summary>
    private async Task<IActionResult> ChuyenToiVeAsync(string noiDung, CancellationToken ct)
    {
        var raw = (noiDung ?? "").Trim();

        // 1) URL đầy đủ: .../ve/xac-thuc/{raw}?sig={sig}
        var i = raw.IndexOf("/ve/xac-thuc/", StringComparison.OrdinalIgnoreCase);
        if (i >= 0)
        {
            var phan = raw[(i + "/ve/xac-thuc/".Length)..];
            var hoi = phan.IndexOf('?');
            if (hoi > 0)
            {
                var r = phan[..hoi];
                var q = phan[(hoi + 1)..];
                var sig = q.Split('&')
                    .Select(p => p.Split('=', 2))
                    .FirstOrDefault(kv => kv.Length == 2 && kv[0] == "sig")?[1];

                if (r.Length > 0 && !string.IsNullOrWhiteSpace(sig))
                {
                    return RedirectToAction("XacThuc", "Ve",
                        new { raw = r, sig = Uri.UnescapeDataString(sig) });
                }
            }
        }

        // 2) Dạng "raw|sig"
        var tach = raw.Split('|');
        if (tach.Length == 2 && tach[0].Trim().Length > 0 && tach[1].Trim().Length > 0)
            return RedirectToAction("XacThuc", "Ve",
                new { raw = tach[0].Trim(), sig = tach[1].Trim() });

        // 3) Mã đơn (BK…) — nhân viên gõ tay khi ảnh mờ
        var maDon = raw.ToUpperInvariant();
        var don = await _db.DatChos.AsNoTracking()
            .Where(d => d.MaCode.ToUpper() == maDon)
            .Select(d => new
            {
                d.MaCode,
                MaVeDienTu = d.DsVe.OrderBy(v => v.Ghe.ViTri)
                                   .Select(v => (Guid?)v.MaVeDienTu).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (don?.MaVeDienTu is Guid maVeDon)
            return ChuyenTheoVe(maVeDon, don.MaCode);

        // 4) GUID vé điện tử (dán trực tiếp)
        if (Guid.TryParse(raw, out var guid))
        {
            var maCode = await _db.Ves.AsNoTracking()
                .Where(v => v.MaVeDienTu == guid)
                .Select(v => v.DatCho.MaCode)
                .FirstOrDefaultAsync(ct);

            if (maCode is not null)
                return ChuyenTheoVe(guid, maCode);
        }

        TempData["Loi"] = "Không nhận ra vé từ nội dung này. Hãy dán ảnh QR rõ hơn, " +
                          "hoặc nhập mã đơn (dạng BK261029A1B2C3D4E5F6).";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult ChuyenTheoVe(Guid maVeDienTu, string maDon)
    {
        var raw = $"{maVeDienTu:N}.{maDon}";
        var sig = QrCodeService.ChuKy(raw, _emailOpt.QrSigningKey);
        return RedirectToAction("XacThuc", "Ve", new { raw, sig });
    }
}

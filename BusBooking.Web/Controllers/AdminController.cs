using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Controllers;

[Authorize(Roles = VaiTro.QuanTri)]
[Route("admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly IReportService _report;
    private readonly IBookingService _booking;
    private readonly IPaymentService _payment;
    private readonly IEmailQueue _emailQueue;
    private readonly ILichChayService _lichChay;
    private readonly IAuditService _audit;
    private readonly INhanVienService _nhanVien;
    private readonly IWebHostEnvironment _env;

    public AdminController(AppDbContext db, IReportService report,
                           IBookingService booking, IPaymentService payment,
                           IEmailQueue emailQueue,
                           ILichChayService lichChay, IAuditService audit,
                           INhanVienService nhanVien, IWebHostEnvironment env)
    {
        _db = db;
        _report = report;
        _booking = booking;
        _payment = payment;
        _emailQueue = emailQueue;
        _lichChay = lichChay;
        _audit = audit;
        _nhanVien = nhanVien;
        _env = env;
    }

    /* ==================== DASHBOARD ==================== */
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Kpi = await _report.KpiAsync(ct);
        ViewBag.Nam = MuiGio.Today.Year;
        ViewBag.DanhSachTuyen = await _db.TuyenXes.AsNoTracking()
            .Where(t => t.TrangThai == 1).OrderBy(t => t.TenTuyen).ToListAsync(ct);

        var homNay = DateOnly.FromDateTime(MuiGio.Today);

        // Top tuyến tính theo THÁNG NÀY (khớp thẻ doanh thu), top xe theo 21 NGÀY
        // TỚI (khớp lịch đang mở bán — lấp đầy của chuyến đã chạy là số liệu chết).
        ViewBag.TopTuyen = await _report.TopTuyenDoanhThuAsync(
            MuiGio.Today.Year, MuiGio.Today.Month, 5, ct);
        ViewBag.TopXe = await _report.TopXeLapDayAsync(homNay, homNay.AddDays(21), 5, ct);
        ViewBag.VanHanh = await _report.VanHanhAsync(ct);
        ViewBag.HoatDong = await _report.HoatDongGanDayAsync(8, ct);

        return View();
    }

    [HttpGet("doanh-thu-thang")]
    public async Task<IActionResult> DoanhThuThang(int? nam, CancellationToken ct)
    {
        var y = nam ?? MuiGio.Today.Year;
        var data = await _report.DoanhThuTheoThangAsync(y, ct);

        return Json(new
        {
            nam = y,
            labels = data.Select(x => $"T{x.Thang}").ToArray(),
            doanhThu = data.Select(x => x.DoanhThu).ToArray(),
            soDon = data.Select(x => x.SoDon).ToArray(),
            daHoan = data.Select(x => x.DaHoan).ToArray(),
            /* false = tháng không có giao dịch nào. Trình duyệt dùng cờ này để
               KHÔNG vẽ cột, thay vì vẽ cột 0 (dễ bị đọc thành "doanh thu = 0"). */
            coGiaoDich = data.Select(x => x.CoGiaoDich).ToArray(),
            tongDoanhThu = data.Sum(x => x.DoanhThu),
            tongDaHoan = data.Sum(x => x.DaHoan),
            tongDon = data.Sum(x => x.SoDon),
            thangHienTai = y == MuiGio.Today.Year ? MuiGio.Today.Month : 12
        });
    }

    [HttpGet("ti-le-lap-day")]
    public async Task<IActionResult> TiLeLapDay(DateTime? tuNgay, DateTime? denNgay,
                                                int? maTuyen, CancellationToken ct)
    {
        var tu = DateOnly.FromDateTime(tuNgay ?? MuiGio.Today.AddDays(-30));
        var den = DateOnly.FromDateTime(denNgay ?? MuiGio.Today.AddDays(7));
        if (den < tu) (tu, den) = (den, tu);

        /* Trần 366 ngày: biểu đồ tỉ lệ lấp đầy vẽ theo từng ngày, chọn khoảng
           10 năm sẽ sinh vài nghìn điểm và treo trình duyệt. */
        const int SoNgayToiDa = 366;
        var biCat = den.DayNumber - tu.DayNumber > SoNgayToiDa;
        if (biCat) den = tu.AddDays(SoNgayToiDa);

        var (chiTiet, theoTuyen, trungBinh) =
            await _report.TiLeLapDayAsync(tu, den, maTuyen, ct);

        var homNay = DateOnly.FromDateTime(MuiGio.Today);

        // Một đường tổng/ngày cho tuyến đang chọn: tách rõ đã chạy và sắp tới
        var theoNgay = chiTiet
            .GroupBy(x => x.Ngay)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var tong = g.Sum(x => x.TongGhe);
                var ban = g.Sum(x => x.GheDaBan);
                var daTT = g.Sum(x => x.GheDaThanhToan);
                return new
                {
                    ngay = g.Key,
                    tiLe = tong == 0 ? 0 : Math.Round(ban * 100.0 / tong, 2),
                    daChay = DateOnly.ParseExact(g.Key, "yyyy-MM-dd") <= homNay,
                    /* Tách ba loại ghế để tooltip nói rõ: đã thanh toán · đã bán
                       chưa thanh toán · còn trống. */
                    tongGhe = tong,
                    daBan = ban,
                    daThanhToan = daTT,
                    conTrong = tong - ban
                };
            })
            .ToList();

        return Json(new
        {
            tuNgay = tu.ToString("yyyy-MM-dd"),
            denNgay = den.ToString("yyyy-MM-dd"),
            biCat,
            ngay = theoNgay.Select(x => x.ngay).ToArray(),
            tiLeNgay = theoNgay.Select(x => x.tiLe).ToArray(),
            daChay = theoNgay.Select(x => x.daChay).ToArray(),
            tongGheNgay = theoNgay.Select(x => x.tongGhe).ToArray(),
            daBanNgay = theoNgay.Select(x => x.daBan).ToArray(),
            daThanhToanNgay = theoNgay.Select(x => x.daThanhToan).ToArray(),
            conTrongNgay = theoNgay.Select(x => x.conTrong).ToArray(),
            homNay = homNay.ToString("yyyy-MM-dd"),
            chiTiet,
            theoTuyen,
            tiLeTrungBinh = trungBinh
        });
    }

    /* ==================== QUẢN LÝ TUYẾN ==================== */
    [HttpGet("tuyen")]
    public async Task<IActionResult> Tuyen(string? tuKhoa, byte? trangThai, CancellationToken ct)
    {
        var q = _db.TuyenXes.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(tuKhoa))
            q = q.Where(t => t.TenTuyen.Contains(tuKhoa) || t.MaCode.Contains(tuKhoa));
        if (trangThai is not null)
            q = q.Where(t => t.TrangThai == trangThai);

        var rows = await q.OrderBy(t => t.TenTuyen)
            .Select(t => new TuyenAdminDto(
                t.MaTuyen, t.MaCode, t.TenTuyen, t.BenDi.TenBen, t.BenDen.TenBen,
                t.KhoangCachKm, t.ThoiGianPhut, t.GiaVeCoBan ?? 0, t.TrangThai,
                t.DsChuyen.Count(c => c.TrangThai != 0)))
            .ToListAsync(ct);

        ViewBag.TuKhoa = tuKhoa;
        ViewBag.TrangThai = trangThai;
        return View(rows);
    }

    [HttpGet("tuyen/tao")]
    public async Task<IActionResult> TaoTuyen(CancellationToken ct)
        => View("FormTuyen", await DungFormTuyenAsync(null, ct));

    [HttpPost("tuyen/tao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoTuyen(TuyenFormVm vm, CancellationToken ct)
    {
        await KiemTraTuyenAsync(vm, null, ct);
        if (!ModelState.IsValid) return View("FormTuyen", await DungFormTuyenAsync(vm, ct));

        var t = new TuyenXe
        {
            MaCode = vm.MaCode.Trim().ToUpperInvariant(),
            TenTuyen = vm.TenTuyen?.Trim() ?? "",
            MaBenDi = vm.MaBenDi,
            MaBenDen = vm.MaBenDen,
            KhoangCachKm = vm.KhoangCachKm,
            ThoiGianPhut = vm.ThoiGianPhut,
            GiaVeCoBan = vm.GiaVeCoBan,
            TrangThai = vm.TrangThai
        };
        _db.TuyenXes.Add(t);

        try
        {
            await _db.SaveChangesAsync(ct);
            TempData["ThongBao"] = $"Đã thêm tuyến {t.TenTuyen}.";
            return RedirectToAction(nameof(Tuyen));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.MaCode), ThongDiepTrungKhoa(ex, "Mã tuyến đã tồn tại."));
            return View("FormTuyen", await DungFormTuyenAsync(vm, ct));
        }
    }

    [HttpGet("tuyen/{id:int}/sua")]
    public async Task<IActionResult> SuaTuyen(int id, CancellationToken ct)
    {
        var t = await _db.TuyenXes.AsNoTracking().FirstOrDefaultAsync(x => x.MaTuyen == id, ct);
        if (t is null) return NotFound();

        var vm = new TuyenFormVm
        {
            MaTuyen = t.MaTuyen,
            MaCode = t.MaCode,
            TenTuyen = t.TenTuyen,
            MaBenDi = t.MaBenDi,
            MaBenDen = t.MaBenDen,
            KhoangCachKm = t.KhoangCachKm,
            ThoiGianPhut = t.ThoiGianPhut,
            GiaVeCoBan = t.GiaVeCoBan ?? 0,
            TrangThai = t.TrangThai
        };
        return View("FormTuyen", await DungFormTuyenAsync(vm, ct));
    }

    [HttpPost("tuyen/{id:int}/sua")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaTuyen(int id, TuyenFormVm vm, CancellationToken ct)
    {
        await KiemTraTuyenAsync(vm, id, ct);
        if (!ModelState.IsValid) return View("FormTuyen", await DungFormTuyenAsync(vm, ct));

        var t = await _db.TuyenXes.FirstOrDefaultAsync(x => x.MaTuyen == id, ct);
        if (t is null) return NotFound();

        t.MaCode = vm.MaCode.Trim().ToUpperInvariant();
        t.TenTuyen = vm.TenTuyen?.Trim() ?? t.TenTuyen;
        t.MaBenDi = vm.MaBenDi;
        t.MaBenDen = vm.MaBenDen;
        t.KhoangCachKm = vm.KhoangCachKm;
        t.ThoiGianPhut = vm.ThoiGianPhut;
        t.GiaVeCoBan = vm.GiaVeCoBan;
        t.TrangThai = vm.TrangThai;

        try
        {
            await _db.SaveChangesAsync(ct);
            TempData["ThongBao"] = "Đã cập nhật tuyến.";
            return RedirectToAction(nameof(Tuyen));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.MaCode), ThongDiepTrungKhoa(ex, "Mã tuyến đã tồn tại."));
            return View("FormTuyen", await DungFormTuyenAsync(vm, ct));
        }
    }

    [HttpPost("tuyen/{id:int}/doi-trang-thai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiTrangThaiTuyen(int id, CancellationToken ct)
    {
        var t = await _db.TuyenXes.FirstOrDefaultAsync(x => x.MaTuyen == id, ct);
        if (t is null) return NotFound();

        if (t.TrangThai == 1)
        {
            var conChuyen = await _db.ChuyenXes.AnyAsync(c =>
                c.MaTuyen == id && c.TrangThai != 0 &&
                c.NgayDi >= DateOnly.FromDateTime(MuiGio.Today), ct);

            if (conChuyen)
            {
                TempData["Loi"] = "Tuyến còn chuyến sắp chạy. Hãy đóng/hủy các chuyến trước khi ẩn tuyến.";
                return RedirectToAction(nameof(Tuyen));
            }
        }

        t.TrangThai = (byte)(t.TrangThai == 1 ? 0 : 1);
        await _db.SaveChangesAsync(ct);
        TempData["ThongBao"] = t.TrangThai == 1 ? "Đã mở lại tuyến." : "Đã ẩn tuyến.";
        return RedirectToAction(nameof(Tuyen));
    }

    /* ==================== QUẢN LÝ NHÀ XE ==================== */
    [HttpGet("nha-xe")]
    public async Task<IActionResult> NhaXe(string? tuKhoa, byte? trangThai, CancellationToken ct)
    {
        var q = _db.NhaXes.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(tuKhoa))
            q = q.Where(n => n.TenNhaXe.Contains(tuKhoa) || n.MaCode.Contains(tuKhoa));
        if (trangThai is not null)
            q = q.Where(n => n.TrangThai == trangThai);

        var rows = await q.OrderBy(n => n.TenNhaXe)
            .Select(n => new NhaXeAdminDto(
                n.MaNhaXe, n.MaCode, n.TenNhaXe, n.MauLogo, n.AnhUrl,
                n.TinhThanh, n.DiemDanhGia, n.DsXe.Count(), n.TrangThai))
            .ToListAsync(ct);

        ViewBag.TuKhoa = tuKhoa;
        ViewBag.TrangThai = trangThai;
        return View(rows);
    }

    [HttpGet("nha-xe/tao")]
    public IActionResult TaoNhaXe() => View("FormNhaXe", new NhaXeFormVm());

    [HttpPost("nha-xe/tao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoNhaXe(NhaXeFormVm vm, CancellationToken ct)
    {
        await KiemTraNhaXeAsync(vm, null, ct);
        if (!ModelState.IsValid) return View("FormNhaXe", vm);

        var n = new NhaXe
        {
            MaCode = vm.MaCode.Trim().ToUpperInvariant(),
            TenNhaXe = vm.TenNhaXe.Trim(),
            MoTa = vm.MoTa?.Trim(),
            MauLogo = vm.MauLogo,
            AnhUrl = vm.AnhUrl,
            DiemDanhGia = vm.DiemDanhGia,
            TinhThanh = vm.TinhThanh?.Trim(),
            TrangThai = vm.TrangThai
        };

        await LuuAnhNhaXeAsync(vm, ct);
        if (!ModelState.IsValid) return View("FormNhaXe", vm);

        n.AnhUrl = vm.AnhUrl;

        _db.NhaXes.Add(n);
        try
        {
            await _db.SaveChangesAsync(ct);
            await _audit.GhiAsync("ThemNhaXe", $"NhaXe:{n.MaNhaXe}", $"{n.MaCode} · {n.TenNhaXe}", ct);
            TempData["ThongBao"] = $"Đã thêm nhà xe {n.TenNhaXe}.";
            return RedirectToAction(nameof(NhaXe));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.MaCode), ThongDiepTrungKhoa(ex, "Mã nhà xe đã tồn tại."));
            return View("FormNhaXe", vm);
        }
    }

    [HttpGet("nha-xe/{id:int}/sua")]
    public async Task<IActionResult> SuaNhaXe(int id, CancellationToken ct)
    {
        var n = await _db.NhaXes.AsNoTracking().FirstOrDefaultAsync(x => x.MaNhaXe == id, ct);
        if (n is null) return NotFound();

        var vm = new NhaXeFormVm
        {
            MaNhaXe = n.MaNhaXe,
            MaCode = n.MaCode,
            TenNhaXe = n.TenNhaXe,
            MoTa = n.MoTa,
            MauLogo = n.MauLogo,
            AnhUrl = n.AnhUrl,
            DiemDanhGia = n.DiemDanhGia,
            TinhThanh = n.TinhThanh,
            TrangThai = n.TrangThai
        };
        return View("FormNhaXe", vm);
    }

    [HttpPost("nha-xe/{id:int}/sua")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaNhaXe(int id, NhaXeFormVm vm, CancellationToken ct)
    {
        await KiemTraNhaXeAsync(vm, id, ct);
        if (!ModelState.IsValid) return View("FormNhaXe", vm);

        var n = await _db.NhaXes.FirstOrDefaultAsync(x => x.MaNhaXe == id, ct);
        if (n is null) return NotFound();

        await LuuAnhNhaXeAsync(vm, ct);
        if (!ModelState.IsValid) return View("FormNhaXe", vm);

        n.MaCode = vm.MaCode.Trim().ToUpperInvariant();
        n.TenNhaXe = vm.TenNhaXe.Trim();
        n.MoTa = vm.MoTa?.Trim();
        n.MauLogo = vm.MauLogo;

        // Chỉ đổi ảnh khi có tệp mới; ảnh cũ bị xóa khỏi đĩa để không phình dần
        if (!string.IsNullOrWhiteSpace(vm.AnhUrl))
        {
            var anhCu = n.AnhUrl;
            n.AnhUrl = vm.AnhUrl;
            if (!string.Equals(anhCu, n.AnhUrl, StringComparison.OrdinalIgnoreCase))
                XoaAnhNhaXeCu(anhCu);
        }

        n.DiemDanhGia = vm.DiemDanhGia;
        n.TinhThanh = vm.TinhThanh?.Trim();
        n.TrangThai = vm.TrangThai;

        try
        {
            await _db.SaveChangesAsync(ct);
            await _audit.GhiAsync("SuaNhaXe", $"NhaXe:{n.MaNhaXe}", n.MaCode, ct);
            TempData["ThongBao"] = "Đã cập nhật nhà xe.";
            return RedirectToAction(nameof(NhaXe));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.MaCode), ThongDiepTrungKhoa(ex, "Mã nhà xe đã tồn tại."));
            return View("FormNhaXe", vm);
        }
    }

    [HttpPost("nha-xe/{id:int}/doi-trang-thai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiTrangThaiNhaXe(int id, CancellationToken ct)
    {
        var n = await _db.NhaXes.FirstOrDefaultAsync(x => x.MaNhaXe == id, ct);
        if (n is null) return NotFound();

        if (n.TrangThai == 1)
        {
            var conXe = await _db.ChuyenXes.AnyAsync(c =>
                c.Xe.MaNhaXe == id && c.TrangThai != 0 &&
                c.NgayDi >= DateOnly.FromDateTime(MuiGio.Today), ct);

            if (conXe)
            {
                TempData["Loi"] = "Nhà xe còn chuyến sắp chạy. Hãy đóng/hủy các chuyến trước.";
                return RedirectToAction(nameof(NhaXe));
            }
        }

        n.TrangThai = (byte)(n.TrangThai == 1 ? 0 : 1);
        await _db.SaveChangesAsync(ct);
        TempData["ThongBao"] = n.TrangThai == 1 ? "Đã mở lại nhà xe." : "Đã ẩn nhà xe.";
        return RedirectToAction(nameof(NhaXe));
    }

    /* ==================== QUẢN LÝ XE ==================== */
    [HttpGet("xe")]
    public async Task<IActionResult> Xe(string? tuKhoa, byte? trangThai, int? maNhaXe,
                                        CancellationToken ct)
    {
        var q = _db.Xes.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(tuKhoa))
            q = q.Where(x => x.BienSo.Contains(tuKhoa) || x.LoaiXe.Contains(tuKhoa));
        if (trangThai is not null)
            q = q.Where(x => x.TrangThai == trangThai);
        if (maNhaXe is not null)
            q = q.Where(x => x.MaNhaXe == maNhaXe);

        var rows = await q.OrderBy(x => x.BienSo)
            .Select(x => new XeAdminDto(
                x.MaXe, x.BienSo, x.LoaiXe, x.SoTang, x.SoGhe, x.VipMoiTang,
                x.NhaXe != null ? x.NhaXe.TenNhaXe : null,
                x.NhaXe != null ? x.NhaXe.TinhThanh : null,
                x.TrangThai,
                _db.ChuyenXes.Count(c => c.MaXe == x.MaXe && c.TrangThai != 0)))
            .ToListAsync(ct);

        ViewBag.TuKhoa = tuKhoa;
        ViewBag.TrangThai = trangThai;
        ViewBag.MaNhaXe = maNhaXe;
        ViewBag.DanhSachNhaXe = await _db.NhaXes.AsNoTracking()
            .OrderBy(n => n.TenNhaXe).ToListAsync(ct);
        return View(rows);
    }

    [HttpGet("xe/tao")]
    public async Task<IActionResult> TaoXe(CancellationToken ct)
        => View("FormXe", await DungFormXeAsync(null, ct));

    [HttpPost("xe/tao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoXe(XeFormVm vm, CancellationToken ct)
    {
        await KiemTraXeAsync(vm, null, ct);
        if (!ModelState.IsValid) return View("FormXe", await DungFormXeAsync(vm, ct));

        var xe = new Xe
        {
            BienSo = vm.BienSo.Trim().ToUpperInvariant(),
            LoaiXe = vm.LoaiXe.Trim(),
            SoTang = vm.SoTang,
            SoGhe = vm.SoGhe,
            VipMoiTang = vm.VipMoiTang,
            MaNhaXe = vm.MaNhaXe,
            TrangThai = vm.TrangThai
        };

        // Gắn sơ đồ ghế vào navigation để EF tự điền MaXe sau khi insert xe
        // (một lần SaveChanges, tránh cảnh xe được tạo nhưng ghế thất bại).
        foreach (var g in TaoGhe(0, vm.SoGhe, vm.SoTang, vm.VipMoiTang))
            xe.DsGhe.Add(g);

        _db.Xes.Add(xe);
        try
        {
            await _db.SaveChangesAsync(ct);

            TempData["ThongBao"] = $"Đã thêm xe {xe.BienSo} và sinh {vm.SoGhe} ghế.";
            return RedirectToAction(nameof(Xe));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.BienSo), ThongDiepTrungKhoa(ex, "Biển số đã tồn tại."));
            return View("FormXe", await DungFormXeAsync(vm, ct));
        }
    }

    [HttpGet("xe/{id:int}/sua")]
    public async Task<IActionResult> SuaXe(int id, CancellationToken ct)
    {
        var x = await _db.Xes.AsNoTracking().FirstOrDefaultAsync(e => e.MaXe == id, ct);
        if (x is null) return NotFound();

        var vm = new XeFormVm
        {
            MaXe = x.MaXe,
            BienSo = x.BienSo,
            LoaiXe = x.LoaiXe,
            SoTang = x.SoTang,
            SoGhe = x.SoGhe,
            VipMoiTang = x.VipMoiTang,
            MaNhaXe = x.MaNhaXe,
            TrangThai = x.TrangThai
        };
        return View("FormXe", await DungFormXeAsync(vm, ct));
    }

    [HttpPost("xe/{id:int}/sua")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaXe(int id, XeFormVm vm, CancellationToken ct)
    {
        await KiemTraXeAsync(vm, id, ct);
        if (!ModelState.IsValid) return View("FormXe", await DungFormXeAsync(vm, ct));

        var xe = await _db.Xes.FirstOrDefaultAsync(x => x.MaXe == id, ct);
        if (xe is null) return NotFound();

        var coChuyen = await _db.ChuyenXes.AnyAsync(c => c.MaXe == id, ct);
        var doiSoDo = xe.SoGhe != vm.SoGhe || xe.SoTang != vm.SoTang || xe.VipMoiTang != vm.VipMoiTang;

        if (coChuyen && doiSoDo)
        {
            ModelState.AddModelError(string.Empty,
                "Xe đã được xếp chuyến: không thể đổi số ghế/số tầng/số ghế VIP. " +
                "Hãy tạo xe mới nếu cần sơ đồ khác.");
            return View("FormXe", await DungFormXeAsync(vm, ct));
        }

        xe.BienSo = vm.BienSo.Trim().ToUpperInvariant();
        xe.LoaiXe = vm.LoaiXe.Trim();
        xe.MaNhaXe = vm.MaNhaXe;
        xe.TrangThai = vm.TrangThai;

        try
        {
            if (doiSoDo)
            {
                xe.SoGhe = vm.SoGhe;
                xe.SoTang = vm.SoTang;
                xe.VipMoiTang = vm.VipMoiTang;

                var gheCu = await _db.Ghes.Where(g => g.MaXe == id).ToListAsync(ct);
                _db.Ghes.RemoveRange(gheCu);
                _db.Ghes.AddRange(TaoGhe(id, vm.SoGhe, vm.SoTang, vm.VipMoiTang));
            }

            await _db.SaveChangesAsync(ct);
            TempData["ThongBao"] = "Đã cập nhật xe.";
            return RedirectToAction(nameof(Xe));
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(nameof(vm.BienSo), ThongDiepTrungKhoa(ex, "Biển số đã tồn tại."));
            return View("FormXe", await DungFormXeAsync(vm, ct));
        }
    }

    [HttpPost("xe/{id:int}/doi-trang-thai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiTrangThaiXe(int id, CancellationToken ct)
    {
        var x = await _db.Xes.FirstOrDefaultAsync(e => e.MaXe == id, ct);
        if (x is null) return NotFound();

        if (x.TrangThai == 1)
        {
            var conChuyen = await _db.ChuyenXes.AnyAsync(c =>
                c.MaXe == id && c.TrangThai != 0 &&
                c.NgayDi >= DateOnly.FromDateTime(MuiGio.Today), ct);

            if (conChuyen)
            {
                TempData["Loi"] = "Xe còn chuyến sắp chạy. Hãy đóng/hủy các chuyến trước.";
                return RedirectToAction(nameof(Xe));
            }
        }

        x.TrangThai = (byte)(x.TrangThai == 1 ? 0 : 1);
        await _db.SaveChangesAsync(ct);
        TempData["ThongBao"] = x.TrangThai == 1 ? "Đã mở lại xe." : "Đã ẩn xe.";
        return RedirectToAction(nameof(Xe));
    }

    /* ==================== CẤU HÌNH GIÁ ==================== */
    [HttpGet("cau-hinh")]
    public async Task<IActionResult> CauHinh(CancellationToken ct)
    {
        var vm = new CauHinhVm
        {
            PhuThuVip = await LayCauHinhDecimalAsync("PhuThuVip", 0, ct),
            ThoiGianQuayDau = await LayCauHinhIntAsync("ThoiGianQuayDau", 30, ct)
        };
        return View(vm);
    }

    [HttpPost("cau-hinh")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CauHinh(CauHinhVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(vm);

        await LuuCauHinhAsync("PhuThuVip",
            vm.PhuThuVip.ToString(CultureInfo.InvariantCulture), ct);
        await LuuCauHinhAsync("ThoiGianQuayDau",
            vm.ThoiGianQuayDau.ToString(CultureInfo.InvariantCulture), ct);
        await _db.SaveChangesAsync(ct);

        TempData["ThongBao"] = "Đã lưu cấu hình giá.";
        return RedirectToAction(nameof(CauHinh));
    }

    /* ==================== QUẢN LÝ CHUYẾN XE ==================== */
    [HttpGet("chuyen")]
    public async Task<IActionResult> Chuyen(DateTime? ngay, int? maTuyen, byte? trangThai,
                                            int? maXe, int page = 1,
                                            CancellationToken ct = default)
    {
        var d = DateOnly.FromDateTime(ngay ?? MuiGio.Today);

        var q = _db.ChuyenXes.AsNoTracking().Where(c => c.NgayDi == d);
        if (maTuyen is not null) q = q.Where(c => c.MaTuyen == maTuyen);
        if (trangThai is not null) q = q.Where(c => c.TrangThai == trangThai);
        if (maXe is not null) q = q.Where(c => c.MaXe == maXe);

        var raw = await q.OrderBy(c => c.GioKhoiHanh).ThenBy(c => c.Tuyen.TenTuyen)
            .Select(c => new
            {
                c.MaChuyen,
                c.MaTuyen,
                c.MaXe,
                TenTuyen = c.Tuyen.TenTuyen,
                BienSo = c.Xe.BienSo,
                c.NgayDi,
                c.GioKhoiHanh,
                c.GiaVeCoBan,
                c.TrangThai,
                ThoiGianPhut = c.Tuyen.ThoiGianPhut,
                TinhThanhTuyen = c.Tuyen.BenDi.TinhThanh,
                TinhThanhDen = c.Tuyen.BenDen.TinhThanh,
                TinhThanhNhaXe = c.Xe.NhaXe == null ? null : c.Xe.NhaXe.TinhThanh,
                TongGhe = c.DsGhe.Count(),
                DaBan = c.DsGhe.Count(g => g.TrangThai == 2),
                DangGiu = c.DsGhe.Count(g => g.TrangThai == 1),
                CoVip = c.DsGhe.Any(g => g.Ghe.LoaiGhe == 2)
            })
            .ToListAsync(ct);

        var phuThu = await LayCauHinhDecimalAsync("PhuThuVip", 0, ct);
        var quayDau = await _lichChay.PhutQuayDauAsync(ct);

        var conflict = new HashSet<int>();
        var theoXe = raw.GroupBy(x => x.MaXe);
        foreach (var nhom in theoXe)
        {
            var ds = nhom.OrderBy(x => x.GioKhoiHanh).ToList();
            for (var i = 0; i < ds.Count; i++)
            {
                var a = ds[i];
                var aEnd = a.NgayDi.ToDateTime(a.GioKhoiHanh)
                    .AddMinutes(LichChay.ThoiGianChiemCho(a.ThoiGianPhut, quayDau));

                for (var j = i + 1; j < ds.Count; j++)
                {
                    var b = ds[j];
                    var bStart = b.NgayDi.ToDateTime(b.GioKhoiHanh);
                    if (bStart < aEnd)
                    {
                        conflict.Add(a.MaChuyen);
                        conflict.Add(b.MaChuyen);
                    }
                }
            }
        }

        var rows = raw.Select(x => new ChuyenAdminDto(
            x.MaChuyen, x.TenTuyen, x.BienSo, x.NgayDi, x.GioKhoiHanh,
            x.GiaVeCoBan, x.TrangThai, x.TongGhe, x.DaBan, x.DangGiu,
            x.MaTuyen, x.MaXe,
            Math.Round(x.GiaVeCoBan * (1 + phuThu / 100m), 0),
            x.CoVip,
            conflict.Contains(x.MaChuyen),
            KhacVung(x.TinhThanhNhaXe, x.TinhThanhTuyen, x.TinhThanhDen)))
            .ToList();

        const int pageSize = 50;
        page = Math.Max(page, 1);
        var total = rows.Count;
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);

        ViewBag.Page = page;
        ViewBag.TotalPages = totalPages;
        ViewBag.Total = total;

        ViewBag.Ngay = d.ToString("yyyy-MM-dd");
        ViewBag.MaTuyen = maTuyen;
        ViewBag.TrangThai = trangThai;
        ViewBag.MaXe = maXe;
        ViewBag.DanhSachTuyen = await _db.TuyenXes.AsNoTracking()
            .OrderBy(t => t.TenTuyen).ToListAsync(ct);
        ViewBag.DanhSachXe = await _db.Xes.AsNoTracking()
            .OrderBy(x => x.BienSo).ToListAsync(ct);

        return View(rows.Skip((page - 1) * pageSize).Take(pageSize).ToList());
    }

    [HttpGet("chuyen/tao")]
    public async Task<IActionResult> TaoChuyen(CancellationToken ct)
        => View("FormChuyen", await DungFormAsync(null, ct));

    [HttpPost("chuyen/tao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoChuyen(ChuyenXeFormVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("FormChuyen", await DungFormAsync(vm, ct));

        if (!ThuGio(vm.GioKhoiHanh, out var gio))
        {
            ModelState.AddModelError(nameof(vm.GioKhoiHanh), "Giờ không hợp lệ (HH:mm).");
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var ngay = DateOnly.FromDateTime(vm.NgayDi);
        if (ngay < DateOnly.FromDateTime(MuiGio.Today))
        {
            ModelState.AddModelError(nameof(vm.NgayDi), "Không thể tạo chuyến trong quá khứ.");
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var tuyen = await _db.TuyenXes.AsNoTracking()
            .Include(t => t.BenDi)
            .Include(t => t.BenDen)
            .FirstOrDefaultAsync(t => t.MaTuyen == vm.MaTuyen, ct);
        if (tuyen is null)
        {
            ModelState.AddModelError(nameof(vm.MaTuyen), "Tuyến không tồn tại.");
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var xe = await _db.Xes.AsNoTracking()
            .Include(x => x.NhaXe)
            .FirstOrDefaultAsync(x => x.MaXe == vm.MaXe, ct);
        if (xe is null)
        {
            ModelState.AddModelError(nameof(vm.MaXe), "Xe không tồn tại.");
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var loiVung = KiemTraVung(tuyen, xe);
        if (loiVung is not null)
        {
            ModelState.AddModelError(nameof(vm.MaXe), loiVung);
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var phut = tuyen.ThoiGianPhut ?? LichChay.PhutMacDinh;

        /* ---------- Tạo lặp hằng ngày ---------- */
        if (vm.LapHangNgay)
        {
            var den = DateOnly.FromDateTime(vm.DenNgay ?? vm.NgayDi);
            if (den < ngay)
            {
                ModelState.AddModelError(nameof(vm.DenNgay), "Ngày kết thúc phải sau ngày bắt đầu.");
                return View("FormChuyen", await DungFormAsync(vm, ct));
            }
            if (den.DayNumber - ngay.DayNumber > 60)
            {
                ModelState.AddModelError(nameof(vm.DenNgay), "Chỉ tạo lặp tối đa 60 ngày mỗi lần.");
                return View("FormChuyen", await DungFormAsync(vm, ct));
            }

            var created = 0;
            var skipped = new List<string>();

            /* Cộng dồn các chuyến vừa tạo trong đợt này: chúng CHƯA được lưu nên
               KiemTraXeBanAsync (đọc từ CSDL) không nhìn thấy. Với tuyến dài
               (thời gian ×2 + quay đầu > 24h) các ngày liên tiếp chồng lên nhau
               mà không ai cảnh báo. */
            var daThem = new List<KhoangDaThem>();

            for (var d = ngay; d <= den; d = d.AddDays(1))
            {
                var conflict = await _lichChay.KiemTraXeBanAsync(
                    vm.MaXe, d, gio, phut, null, ct, daThem);

                if (conflict is not null)
                {
                    skipped.Add($"{d:dd/MM}: {conflict}");
                    continue;
                }

                var (batDau, ketThuc) = LichChay.Khoang(d, gio, phut,
                    await _lichChay.PhutQuayDauAsync(ct));

                _db.ChuyenXes.Add(new ChuyenXe
                {
                    MaTuyen = vm.MaTuyen,
                    MaXe = vm.MaXe,
                    NgayDi = d,
                    GioKhoiHanh = gio,
                    GioDenDuKien = d.ToDateTime(gio).AddMinutes(phut),
                    GiaVeCoBan = vm.GiaVeCoBan,
                    TrangThai = vm.TrangThai,
                    GhiChu = vm.GhiChu,
                    NgayTao = MuiGio.Now
                });

                daThem.Add(new KhoangDaThem(batDau, ketThuc,
                    $"{tuyen.TenTuyen} {gio:HH\\:mm} {d:dd/MM}"));
                created++;
            }

            if (created == 0)
            {
                ModelState.AddModelError(string.Empty,
                    "Không tạo được chuyến nào. " + string.Join("; ", skipped));
                return View("FormChuyen", await DungFormAsync(vm, ct));
            }

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
            {
                ModelState.AddModelError(string.Empty,
                    ThongDiepTrungKhoa(ex, "Có chuyến trùng tuyến/xe/ngày/giờ."));
                return View("FormChuyen", await DungFormAsync(vm, ct));
            }

            TempData["ThongBao"] = $"Đã tạo {created} chuyến." +
                (skipped.Count == 0 ? "" : $" Bỏ qua {skipped.Count} ngày trùng lịch: {string.Join("; ", skipped)}");

            return RedirectToAction(nameof(Chuyen), new { ngay = ngay.ToString("yyyy-MM-dd") });
        }

        /* ---------- Tạo một chuyến ---------- */
        var loiTrung = await _lichChay.KiemTraXeBanAsync(
            vm.MaXe, ngay, gio, tuyen.ThoiGianPhut, null, ct);
        if (loiTrung is not null)
        {
            ModelState.AddModelError(string.Empty, loiTrung);
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var chuyen = new ChuyenXe
        {
            MaTuyen = vm.MaTuyen,
            MaXe = vm.MaXe,
            NgayDi = ngay,
            GioKhoiHanh = gio,
            GioDenDuKien = ngay.ToDateTime(gio).AddMinutes(phut),
            GiaVeCoBan = vm.GiaVeCoBan,
            TrangThai = vm.TrangThai,
            GhiChu = vm.GhiChu,
            NgayTao = MuiGio.Now
        };

        _db.ChuyenXes.Add(chuyen);

        try
        {
            await _db.SaveChangesAsync(ct);
            TempData["ThongBao"] = $"Đã tạo chuyến #{chuyen.MaChuyen} và sinh sơ đồ ghế tự động.";
            return RedirectToAction(nameof(Chuyen), new { ngay = vm.NgayDi.ToString("yyyy-MM-dd") });
        }
        catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
        {
            ModelState.AddModelError(string.Empty,
                ThongDiepTrungKhoa(ex, "Đã tồn tại chuyến cùng tuyến / xe / ngày / giờ khởi hành."));
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }
    }

    [HttpGet("chuyen/{id:int}/sua")]
    public async Task<IActionResult> SuaChuyen(int id, CancellationToken ct)
    {
        var c = await _db.ChuyenXes.AsNoTracking().FirstOrDefaultAsync(x => x.MaChuyen == id, ct);
        if (c is null) return NotFound();

        ViewBag.CoVe = await _db.Ves.AnyAsync(v => v.MaChuyen == id && v.TrangThai != 3, ct);

        var vm = new ChuyenXeFormVm
        {
            MaChuyen = c.MaChuyen,
            MaTuyen = c.MaTuyen,
            MaXe = c.MaXe,
            NgayDi = c.NgayDi.ToDateTime(TimeOnly.MinValue),
            GioKhoiHanh = c.GioKhoiHanh.ToString("HH:mm"),
            GiaVeCoBan = c.GiaVeCoBan,
            TrangThai = c.TrangThai,
            GhiChu = c.GhiChu
        };

        return View("FormChuyen", await DungFormAsync(vm, ct));
    }

    [HttpPost("chuyen/{id:int}/sua")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaChuyen(int id, ChuyenXeFormVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("FormChuyen", await DungFormAsync(vm, ct));

        var c = await _db.ChuyenXes.FirstOrDefaultAsync(x => x.MaChuyen == id, ct);
        if (c is null) return NotFound();

        if (!ThuGio(vm.GioKhoiHanh, out var gio))
        {
            ModelState.AddModelError(nameof(vm.GioKhoiHanh), "Giờ không hợp lệ.");
            ViewBag.CoVe = await _db.Ves.AnyAsync(v => v.MaChuyen == id && v.TrangThai != 3, ct);
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        var ngayMoi = DateOnly.FromDateTime(vm.NgayDi);
        var coVe = await _db.Ves.AnyAsync(v => v.MaChuyen == id && v.TrangThai != 3, ct);

        var doiTuyen = c.MaTuyen != vm.MaTuyen;
        var doiXe = c.MaXe != vm.MaXe;
        var doiNgay = c.NgayDi != ngayMoi;
        var doiGio = c.GioKhoiHanh != gio;
        var doiGia = c.GiaVeCoBan != vm.GiaVeCoBan;

        if (coVe && (doiTuyen || doiXe || doiNgay || doiGio))
        {
            ModelState.AddModelError(string.Empty,
                "Chuyến đã có vé: không thể đổi tuyến, xe, ngày hoặc giờ khởi hành vì sẽ làm lệch sơ đồ ghế. " +
                "Chỉ được sửa giá vé, trạng thái và ghi chú.");
            ViewBag.CoVe = true;
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        if (coVe && vm.TrangThai == 0 && c.TrangThai != 0)
        {
            ModelState.AddModelError(string.Empty,
                "Chuyến đã có vé: hãy dùng nút \"Hủy\" ở danh sách chuyến để hệ thống tự hủy đơn và hoàn tiền.");
            ViewBag.CoVe = true;
            return View("FormChuyen", await DungFormAsync(vm, ct));
        }

        if (!coVe && (doiXe || doiNgay || doiGio))
        {
            var tuyen = await _db.TuyenXes.AsNoTracking()
                .Include(t => t.BenDi)
                .Include(t => t.BenDen)
                .FirstOrDefaultAsync(t => t.MaTuyen == vm.MaTuyen, ct);
            var xe = await _db.Xes.AsNoTracking().Include(x => x.NhaXe)
                .FirstOrDefaultAsync(x => x.MaXe == vm.MaXe, ct);

            if (tuyen is not null && xe is not null)
            {
                var loiVung = KiemTraVung(tuyen, xe);
                if (loiVung is not null)
                {
                    ModelState.AddModelError(nameof(vm.MaXe), loiVung);
                    return View("FormChuyen", await DungFormAsync(vm, ct));
                }

                var loiTrung = await _lichChay.KiemTraXeBanAsync(
                    vm.MaXe, ngayMoi, gio, tuyen.ThoiGianPhut, id, ct);

                if (loiTrung is not null)
                {
                    ModelState.AddModelError(string.Empty, loiTrung);
                    return View("FormChuyen", await DungFormAsync(vm, ct));
                }
            }
        }

        var tuyenCapNhat = await _db.TuyenXes.AsNoTracking()
            .FirstOrDefaultAsync(t => t.MaTuyen == vm.MaTuyen, ct);

        var phuThuVip = await LayCauHinhDecimalAsync("PhuThuVip", 0, ct);

        /* Toàn bộ phần ghi (chuyến + kho ghế) phải nằm trong MỘT transaction:
           trước đây SaveChanges xong mới chạy DELETE/INSERT ghế, lỗi giữa chừng
           để lại chuyến trỏ sang xe mới nhưng kho ghế vẫn của xe cũ (hoặc rỗng).
           Dùng Serializable để chặn luôn trường hợp khách đặt vé chen vào giữa
           bước kiểm tra "chưa có vé" và bước xóa ghế. */
        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync<IActionResult>(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, ct);

            try
            {
                var chuyen = await _db.ChuyenXes.FirstOrDefaultAsync(x => x.MaChuyen == id, ct);
                if (chuyen is null)
                {
                    await tx.RollbackAsync(ct);
                    return NotFound();
                }

                // Kiểm tra lại NGAY TRONG transaction
                var coVeThat = await _db.Ves.AnyAsync(v => v.MaChuyen == id && v.TrangThai != 3, ct);

                if (coVeThat && (doiTuyen || doiXe || doiNgay || doiGio))
                {
                    await tx.RollbackAsync(ct);
                    ModelState.AddModelError(string.Empty,
                        "Chuyến vừa có khách đặt vé nên không thể đổi tuyến, xe, ngày hoặc giờ. " +
                        "Vui lòng tải lại trang và thử lại.");
                    ViewBag.CoVe = true;
                    return View("FormChuyen", await DungFormAsync(vm, ct));
                }

                chuyen.MaTuyen = vm.MaTuyen;
                chuyen.MaXe = vm.MaXe;
                chuyen.NgayDi = ngayMoi;
                chuyen.GioKhoiHanh = gio;
                chuyen.GiaVeCoBan = vm.GiaVeCoBan;
                chuyen.TrangThai = vm.TrangThai;
                chuyen.GhiChu = vm.GhiChu;
                chuyen.GioDenDuKien = ngayMoi.ToDateTime(gio)
                    .AddMinutes(tuyenCapNhat?.ThoiGianPhut ?? LichChay.PhutMacDinh);

                await _db.SaveChangesAsync(ct);

                if (doiXe)
                {
                    await _db.Database.ExecuteSqlRawAsync(
                        "DELETE FROM dbo.ChuyenXe_Ghe WHERE MaChuyen = {0};", new object[] { id });

                    /* Giá ghế phải áp lại phụ thu VIP — bản cũ ghi GiaVe = giá cơ bản
                       cho mọi ghế nên ghế VIP mất phụ thu ngay khi đổi xe. */
                    await _db.Database.ExecuteSqlRawAsync("""
                        INSERT INTO dbo.ChuyenXe_Ghe (MaChuyen, MaGhe, GiaVe, TrangThai)
                        SELECT {0},
                               g.MaGhe,
                               CAST({1} * CASE WHEN g.LoaiGhe = 2
                                               THEN 1 + {3} / 100.0 ELSE 1 END AS DECIMAL(18,0)),
                               0
                        FROM   dbo.Ghe AS g
                        WHERE  g.MaXe = {2};
                        """, new object[] { id, vm.GiaVeCoBan, vm.MaXe, phuThuVip });
                }
                else if (doiGia)
                {
                    await _db.Database.ExecuteSqlRawAsync("""
                        UPDATE g
                        SET    g.GiaVe = CAST({1} * CASE WHEN gh.LoaiGhe = 2
                                                         THEN 1 + {2} / 100.0 ELSE 1 END AS DECIMAL(18,0))
                        FROM   dbo.ChuyenXe_Ghe AS g
                        JOIN   dbo.Ghe AS gh ON gh.MaGhe = g.MaGhe
                        WHERE  g.MaChuyen = {0} AND g.TrangThai = 0;
                        """, new object[] { id, vm.GiaVeCoBan, phuThuVip });
                }

                await tx.CommitAsync(ct);

                await _audit.GhiAsync("SuaChuyen", $"ChuyenXe:{id}",
                    $"giá {vm.GiaVeCoBan:N0}đ" +
                    (doiXe ? $" · đổi xe sang #{vm.MaXe}" : "") +
                    (doiGia ? " · đổi giá" : "") +
                    (doiNgay || doiGio ? $" · {ngayMoi:dd/MM} {gio:HH\\:mm}" : ""), ct);

                TempData["ThongBao"] = "Đã cập nhật chuyến xe.";
                return RedirectToAction(nameof(Chuyen), new { ngay = vm.NgayDi.ToString("yyyy-MM-dd") });
            }
            catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
            {
                await tx.RollbackAsync(ct);
                ModelState.AddModelError(string.Empty, ThongDiepTrungKhoa(ex, "Trùng chuyến."));
                ViewBag.CoVe = coVe;
                return View("FormChuyen", await DungFormAsync(vm, ct));
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    /// <summary>
    /// Hủy (đóng) một chuyến: đóng chuyến trước, rồi mới hủy đơn và hoàn tiền.
    ///
    /// <para>
    /// Thứ tự này quan trọng. Bản cũ hủy từng đơn rồi mới đóng chuyến, nên trong
    /// lúc chạy khách vẫn đặt thêm được — những đơn mới đó không nằm trong danh
    /// sách đã chụp và bị bỏ lại trên một chuyến đã hủy (vé "ma").
    /// <see cref="IBookingService.DatVeAsync"/> từ chối chuyến có TrangThai != 1,
    /// nên sau bước đóng sẽ không còn đơn mới.
    /// </para>
    /// </summary>
    [HttpPost("chuyen/{id:int}/huy")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyChuyen(int id, string ngay, string? lyDo,
                                               CancellationToken ct)
    {
        var c = await _db.ChuyenXes.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaChuyen == id, ct);

        if (c is null) return NotFound();

        // 1. Đóng chuyến bằng một lệnh nguyên tử — chỉ bên thắng mới đi tiếp
        var daDong = await _db.ChuyenXes
            .Where(x => x.MaChuyen == id && x.TrangThai != 0)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.TrangThai, (byte)0), ct);

        if (daDong == 0)
        {
            TempData["Loi"] = "Chuyến này đã được hủy trước đó.";
            return RedirectToAction(nameof(Chuyen), new { ngay });
        }

        var lyDoHuy = string.IsNullOrWhiteSpace(lyDo) ? "Nhà xe hủy chuyến" : lyDo.Trim();

        await _audit.GhiAsync("HuyChuyen", $"ChuyenXe:{id}",
            $"{c.NgayDi:dd/MM} {c.GioKhoiHanh:HH\\:mm} · {lyDoHuy}", ct);

        /* 2. Hủy đơn + hoàn tiền. Dùng CancellationToken.None: nếu admin đóng
              trình duyệt giữa chừng, request bị hủy sẽ làm cổng đã hoàn tiền mà
              CSDL chưa ghi -> lần sau hoàn trùng. */
        var (soDon, soHoan, loi) = await HuyToanBoDonCuaChuyenAsync(id, lyDoHuy);

        var thongDiep = soDon == 0
            ? "Đã hủy chuyến xe."
            : $"Đã hủy chuyến, hủy {soDon} đơn và hoàn {soHoan:N0}đ.";

        if (loi.Count > 0)
        {
            TempData["Loi"] = $"{thongDiep} {loi.Count} đơn cần xử lý tay: " +
                              string.Join(" · ", loi.Take(6)) +
                              (loi.Count > 6 ? $" … và {loi.Count - 6} đơn khác." : "");
            TempData["ThongBao"] = thongDiep;
        }
        else
        {
            TempData["ThongBao"] = thongDiep;
        }

        return RedirectToAction(nameof(Chuyen), new { ngay });
    }

    /* ==================== ĐƠN HÀNG ==================== */
    [HttpGet("don-hang")]
    public async Task<IActionResult> DonHang(string? tuKhoa, byte? trangThai,
        DateTime? tuNgay, DateTime? denNgay, bool choHoanTay = false, bool chuaThu = false,
        int page = 1, CancellationToken ct = default)
    {
        const int pageSize = 20;
        page = Math.Max(page, 1);

        var q = _db.DatChos.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(tuKhoa))
            q = q.Where(x => x.MaCode.Contains(tuKhoa)
                             || x.KhachHang.SoDienThoai.Contains(tuKhoa)
                             || x.KhachHang.HoTen.Contains(tuKhoa));

        if (trangThai is not null)
            q = q.Where(x => x.TrangThai == trangThai);

        if (tuNgay is not null)
            q = q.Where(x => x.NgayTao >= tuNgay);

        if (denNgay is not null)
            q = q.Where(x => x.NgayTao < denNgay.Value.AddDays(1));

        if (choHoanTay)
            q = q.Where(x => x.TrangThai == 2 && x.SoTienHoan > 0
                             && x.DsThanhToan.Any(t => t.TrangThai == 1));

        // Đơn trả tiền tại xe mà nhân viên chưa thu
        if (chuaThu)
            q = q.Where(x => x.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                             && x.TrangThai == TrangThaiDon.ChoThuTaiXe);

        var total = await q.CountAsync(ct);

        var raw = await q.OrderByDescending(x => x.NgayTao)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .Include(x => x.DsThanhToan)
            .AsSplitQuery()
            .ToListAsync(ct);

        var now = MuiGio.Now;
        var rows = raw.Select(x => new DonHangDto(
            x.MaDatCho, x.MaCode, x.KhachHang.HoTen, x.KhachHang.SoDienThoai,
            x.Chuyen.Tuyen.TenTuyen, x.Chuyen.NgayDi, x.Chuyen.GioKhoiHanh,
            x.SoLuongVe, x.TongTien, x.TrangThai, x.NgayTao,
            string.Join(", ", x.DsVe.OrderBy(v => v.Ghe.ViTri).Select(v => v.Ghe.SoGhe)),
            x.DsThanhToan.Any(t => t.TrangThai == 3),
            x.TrangThai == 2 && x.SoTienHoan > 0 && x.DsThanhToan.Any(t => t.TrangThai == 1),
            x.SoTienHoan ?? 0,
            x.Chuyen.NgayDi.ToDateTime(x.Chuyen.GioKhoiHanh) < now,
            x.PhuongThucThanhToan))
            .ToList();

        ViewBag.TuKhoa = tuKhoa;
        ViewBag.TrangThai = trangThai;
        ViewBag.TuNgay = tuNgay?.ToString("yyyy-MM-dd");
        ViewBag.DenNgay = denNgay?.ToString("yyyy-MM-dd");
        ViewBag.ChoHoanTay = choHoanTay;
        ViewBag.ChuaThu = chuaThu;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.Total = total;
        ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize);

        return View(rows);
    }

    /// <summary>Đánh dấu khách không đến cho đơn trả tiền tại xe đã quá giờ chạy.</summary>
    [HttpPost("don-hang/{id:int}/khong-den")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DanhDauKhongDen(int id, CancellationToken ct)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen)
            .FirstOrDefaultAsync(x => x.MaDatCho == id, ct);

        if (don is null) return NotFound();

        if (don.TrangThai != TrangThaiDon.ChoThuTaiXe)
        {
            TempData["Loi"] = "Chỉ đánh dấu không đến cho đơn đang chờ thu tiền tại xe.";
            return RedirectToAction(nameof(DonHang));
        }

        if (don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh) > MuiGio.Now)
        {
            TempData["Loi"] = "Chuyến chưa khởi hành, chưa thể kết luận khách không đến.";
            return RedirectToAction(nameof(DonHang));
        }

        var affected = await _db.DatChos
            .Where(x => x.MaDatCho == id && x.TrangThai == TrangThaiDon.ChoThuTaiXe)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.TrangThai, TrangThaiDon.KhongDen)
                .SetProperty(x => x.KhongDen, true)
                .SetProperty(x => x.NgayCapNhat, MuiGio.Now), ct);

        if (affected == 0)
        {
            TempData["Loi"] = "Đơn vừa được thay đổi. Vui lòng tải lại trang.";
            return RedirectToAction(nameof(DonHang));
        }

        await _db.KhachHangs
            .Where(k => k.MaKhachHang == don.MaKhachHang)
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.SoLanKhongDen,
                                                   k => k.SoLanKhongDen + 1), ct);

        await _audit.GhiAsync("KhongDen", $"DatCho:{id}",
            $"{don.MaCode} · {don.TongTien:N0}đ chưa thu · đánh dấu thủ công", ct);

        TempData["ThongBao"] = $"Đã đánh dấu đơn {don.MaCode} là khách không đến.";
        return RedirectToAction(nameof(DonHang));
    }

    /// <summary>
    /// Báo cáo tiền mặt thu tại xe — dùng để đối chiếu cuối ngày.
    /// Tiền mặt là phần dễ thất thoát nhất nên mọi dòng đều có người thu + giờ thu.
    /// </summary>
    [HttpGet("thu-tien-mat")]
    public async Task<IActionResult> ThuTienMat(DateTime? tuNgay, DateTime? denNgay,
                                                CancellationToken ct)
    {
        var tu = DateOnly.FromDateTime(tuNgay ?? MuiGio.Today);
        var den = DateOnly.FromDateTime(denNgay ?? MuiGio.Today);
        if (den < tu) (tu, den) = (den, tu);

        var tuTime = tu.ToDateTime(TimeOnly.MinValue);
        var denTime = den.AddDays(1).ToDateTime(TimeOnly.MinValue);

        // Các dòng thu tiền mặt đã ghi nhận trong khoảng
        var ds = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.PhuongThuc == "TAIXE" && t.TrangThai == 1
                        && t.ThoiGianTT >= tuTime && t.ThoiGianTT < denTime)
            .Select(t => new
            {
                t.MaDatCho,
                t.SoTien,
                t.ThoiGianTT,
                MaCode = t.DatCho.MaCode,
                KhachHang = t.DatCho.KhachHang.HoTen,
                SoDienThoai = t.DatCho.KhachHang.SoDienThoai,
                NguoiThu = t.DatCho.NguoiThuTien,
                TenTuyen = t.DatCho.Chuyen.Tuyen.TenTuyen,
                NgayDi = t.DatCho.Chuyen.NgayDi,
                Gio = t.DatCho.Chuyen.GioKhoiHanh,
                BienSo = t.DatCho.Chuyen.Xe.BienSo,
                MaChuyen = t.DatCho.MaChuyen
            })
            .ToListAsync(ct);

        // Đơn còn chờ thu (chưa phải doanh thu) — nhắc nhân viên còn nợ tiền
        var choThu = await _db.DatChos.AsNoTracking()
            .Where(d => d.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                        && d.TrangThai == TrangThaiDon.ChoThuTaiXe
                        && d.Chuyen.NgayDi >= tu && d.Chuyen.NgayDi <= den)
            .Select(d => d.TongTien)
            .ToListAsync(ct);

        var vm = new ThuTienMatVm
        {
            Tu = tu,
            Den = den,
            SoDon = ds.Count,
            TongTien = ds.Sum(x => x.SoTien),
            SoDonChoThu = choThu.Count,
            ChoThu = choThu.Sum(),
            TheoChuyen = ds
                .GroupBy(x => new { x.MaChuyen, x.TenTuyen, x.NgayDi, x.Gio, x.BienSo })
                .Select(g => new ThuTienMatChuyenDto(g.Key.MaChuyen, g.Key.TenTuyen,
                    g.Key.NgayDi, g.Key.Gio, g.Key.BienSo, g.Count(), g.Sum(x => x.SoTien)))
                .OrderByDescending(x => x.NgayDi).ThenBy(x => x.Gio)
                .ToList(),
            TheoNhanVien = ds
                .GroupBy(x => string.IsNullOrWhiteSpace(x.NguoiThu) ? "(không rõ)" : x.NguoiThu)
                .Select(g => new ThuTienMatNhanVienDto(g.Key, g.Count(), g.Sum(x => x.SoTien)))
                .OrderByDescending(x => x.TongTien)
                .ToList(),
            ChiTiet = ds
                .OrderByDescending(x => x.ThoiGianTT)
                .Select(x => new ThuTienMatDongDto(x.MaDatCho, x.MaCode, x.KhachHang,
                    x.SoDienThoai, x.TenTuyen, x.NgayDi, x.Gio, x.SoTien, x.ThoiGianTT,
                    x.NguoiThu))
                .ToList()
        };

        return View(vm);
    }

    /// <summary>
    /// Chạy ngay việc quét "không đến" thay vì chờ job nền 10 phút.
    /// Dùng cùng logic với <see cref="KhongDenWorker"/> để kết quả không lệch.
    /// </summary>
    [HttpPost("don-hang/quét-khong-den")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuetKhongDen(CancellationToken ct)
    {
        var so = await KhongDenWorker.XuLyAsync(HttpContext.RequestServices, ct);

        TempData["ThongBao"] = so == 0
            ? "Không có đơn nào cần đánh dấu không đến."
            : $"Đã đánh dấu {so} đơn là khách không đến.";

        return RedirectToAction(nameof(DonHang));
    }

    [HttpGet("don-hang/{id:int}")]
    public async Task<IActionResult> ChiTietDonHang(int id, CancellationToken ct)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.Chuyen).ThenInclude(c => c.Xe)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .Include(x => x.DsThanhToan)
            .Include(x => x.MaGiamGiaNavigation)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.MaDatCho == id, ct);

        if (don is null) return NotFound();
        return View(don);
    }

    [HttpGet("don-hang/xuat-csv")]
    public async Task<IActionResult> XuatCsv(string? tuKhoa, byte? trangThai,
        DateTime? tuNgay, DateTime? denNgay, bool choHoanTay = false,
        CancellationToken ct = default)
    {
        var q = _db.DatChos.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(tuKhoa))
            q = q.Where(x => x.MaCode.Contains(tuKhoa)
                             || x.KhachHang.SoDienThoai.Contains(tuKhoa)
                             || x.KhachHang.HoTen.Contains(tuKhoa));
        if (trangThai is not null)
            q = q.Where(x => x.TrangThai == trangThai);
        if (tuNgay is not null)
            q = q.Where(x => x.NgayTao >= tuNgay);
        if (denNgay is not null)
            q = q.Where(x => x.NgayTao < denNgay.Value.AddDays(1));
        if (choHoanTay)
            q = q.Where(x => x.TrangThai == 2 && x.SoTienHoan > 0
                             && x.DsThanhToan.Any(t => t.TrangThai == 1));

        /* Trần 20.000 dòng là van an toàn bộ nhớ, KHÔNG cắt im lặng: nếu vượt,
           cuối tệp có ghi chú để kế toán biết báo cáo chưa đủ. */
        const int ToiDa = 20_000;
        var tongSoDong = await q.CountAsync(ct);
        var biCat = tongSoDong > ToiDa;

        var raw = await q.OrderByDescending(x => x.NgayTao).Take(ToiDa)
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .Include(x => x.DsThanhToan)
            .AsSplitQuery()
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine("Mã đơn,Khách hàng,SĐT,Tuyến,Ngày đi,Giờ,Số vé,Ghế,Tổng tiền," +
                      "Trạng thái,Phương thức,Đã hoàn,Chờ hoàn tay,Số tiền hoàn," +
                      "Ngày thu tiền mặt,Người thu,Ngày tạo");

        foreach (var x in raw)
        {
            var daHoan = x.DsThanhToan.Any(t => t.TrangThai == 3);
            var choHoan = x.TrangThai == 2 && x.SoTienHoan > 0
                          && x.DsThanhToan.Any(t => t.TrangThai == 1);

            sb.AppendLine(string.Join(",",
                Csv(x.MaCode),
                Csv(x.KhachHang.HoTen),
                Csv(x.KhachHang.SoDienThoai),
                Csv(x.Chuyen.Tuyen.TenTuyen),
                Csv(x.Chuyen.NgayDi.ToString("dd/MM/yyyy")),
                Csv(x.Chuyen.GioKhoiHanh.ToString("HH:mm")),
                x.SoLuongVe.ToString(),
                Csv(string.Join(" ", x.DsVe.OrderBy(v => v.Ghe.ViTri).Select(v => v.Ghe.SoGhe))),
                x.TongTien.ToString(CultureInfo.InvariantCulture),
                Csv(NhanTrangThaiDon(x.TrangThai)),
                Csv(PhuongThucThanhToan.Nhan(x.PhuongThucThanhToan)),
                daHoan ? "Có" : "Không",
                choHoan ? "Có" : "Không",
                (x.SoTienHoan ?? 0).ToString(CultureInfo.InvariantCulture),
                Csv(x.NgayThuTien?.ToString("dd/MM/yyyy HH:mm")),
                Csv(x.NguoiThuTien),
                Csv(x.NgayTao.ToString("dd/MM/yyyy HH:mm"))));
        }

        if (biCat)
        {
            sb.AppendLine(Csv($"# Chỉ xuất {ToiDa:N0}/{tongSoDong:N0} đơn gần nhất — " +
                              "thu hẹp khoảng ngày để lấy đủ."));
        }

        await _audit.GhiAsync("XuatCsv", "DatCho",
            $"{raw.Count:N0} dòng · từ khóa '{tuKhoa}' · trạng thái {trangThai?.ToString() ?? "tất cả"}" +
            (biCat ? $" · CẮT BỚT (tổng {tongSoDong:N0})" : ""), ct);

        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();

        return File(bytes, "text/csv; charset=utf-8",
            $"don-hang-{MuiGio.Now:yyyyMMdd-HHmm}.csv");
    }

    /* ==================== XUẤT BÁO CÁO TỔNG HỢP (CSV cho Excel) ====================
       Một tệp, nhiều mục, ngăn bằng dòng trống — mở bằng Excel là đọc được ngay.
       Chọn CSV thay vì .xlsx vì dự án không có thư viện đọc/ghi Excel; CSV kèm
       BOM UTF-8 thì Excel hiển thị đúng tiếng Việt mà không cần cài gì thêm. */
    [HttpGet("bao-cao/xuat-csv")]
    public async Task<IActionResult> XuatBaoCao(int? nam, CancellationToken ct)
    {
        var y = nam ?? MuiGio.Today.Year;
        var kpi = await _report.KpiAsync(ct);
        var theoThang = await _report.DoanhThuTheoThangAsync(y, ct);
        var topTuyen = await _report.TopTuyenDoanhThuAsync(y, MuiGio.Today.Month, 5, ct);
        var homNay = DateOnly.FromDateTime(MuiGio.Today);
        var topXe = await _report.TopXeLapDayAsync(homNay, homNay.AddDays(21), 5, ct);
        var vanHanh = await _report.VanHanhAsync(ct);

        var sb = new StringBuilder();

        void TieuDe(string ten)
        {
            sb.AppendLine(Csv(ten));
        }

        void Dong(params string[] o)
        {
            sb.AppendLine(string.Join(",", o.Select(Csv)));
        }

        /* --- 1. Tổng quan --- */
        TieuDe($"BÁO CÁO TỔNG HỢP BUSBOOKING — NĂM {y}");
        TieuDe($"Xuất lúc {MuiGio.Now:dd/MM/yyyy HH:mm}");
        sb.AppendLine();

        TieuDe("1. TỔNG QUAN THÁNG " + MuiGio.Today.Month + "/" + y);
        Dong("Chỉ số", "Giá trị");
        /* Số tiền ghi dạng SỐ NGUYÊN TRẦN, không chấm phẩy ngăn nghìn: có dấu
           ngăn nghìn là Excel coi cả cột thành text và không cộng được. */
        Dong("Doanh thu thuần tháng này (đ)", SoTien(kpi.DoanhThuThangNay));
        Dong($"Cùng kỳ tháng trước, {MuiGio.Today.Day} ngày (đ)",
             SoTien(kpi.DoanhThuThangTruoc));
        Dong("Chênh lệch (%)", kpi.TiLeTangTruong is { } tl ? PhanTram(tl) : "—");
        Dong("Đơn đã thanh toán", kpi.DonThangNay.ToString());
        Dong("Vé đã bán", kpi.VeThangNay.ToString());
        Dong("Tỷ lệ lấp đầy 7 ngày tới (%)", PhanTram(kpi.TiLeLapDay));
        Dong("Tỷ lệ lấp đầy 7 ngày qua (%)", PhanTram(kpi.TiLeLapDayQuaKhu));
        sb.AppendLine();

        /* --- 2. Doanh thu theo tháng --- */
        TieuDe($"2. DOANH THU THEO THÁNG — {y}");
        Dong("Tháng", "Doanh thu thuần (đ)", "Số đơn", "Đã hoàn (đ)", "Có giao dịch");
        foreach (var m in theoThang)
        {
            /* Tháng không có giao dịch ghi "Không" chứ không ghi 0 — nếu ghi 0 thì
               người đọc báo cáo hiểu là "bán được nhưng thu về 0 đồng". */
            Dong($"T{m.Thang}",
                 m.CoGiaoDich ? SoTien(m.DoanhThu) : "—",
                 m.CoGiaoDich ? m.SoDon.ToString() : "—",
                 SoTien(m.DaHoan),
                 m.CoGiaoDich ? "Có" : "Không");
        }
        Dong("TỔNG", SoTien(theoThang.Sum(x => x.DoanhThu)),
             theoThang.Sum(x => x.SoDon).ToString(),
             SoTien(theoThang.Sum(x => x.DaHoan)), "");
        sb.AppendLine();

        /* --- 3. Top tuyến --- */
        TieuDe($"3. TOP 5 TUYẾN THEO DOANH THU — THÁNG {MuiGio.Today.Month}/{y}");
        Dong("Hạng", "Tuyến", "Doanh thu (đ)", "Số vé", "Số chuyến");
        if (topTuyen.Count == 0) Dong("—", "Chưa có doanh thu trong tháng", "", "", "");
        var hang = 0;
        foreach (var t in topTuyen)
        {
            hang++;
            Dong(hang.ToString(), t.TenTuyen, SoTien(t.DoanhThu),
                 t.SoVe.ToString(), t.SoChuyen.ToString());
        }
        sb.AppendLine();

        /* --- 4. Top xe --- */
        TieuDe("4. TOP 5 XE THEO TỶ LỆ LẤP ĐẦY — 21 NGÀY TỚI");
        Dong("Hạng", "Biển số", "Loại xe", "Ghế đã bán", "Tổng ghế", "Tỷ lệ (%)");
        if (topXe.Count == 0) Dong("—", "Chưa có chuyến trong 21 ngày tới", "", "", "", "");
        hang = 0;
        foreach (var x in topXe)
        {
            hang++;
            Dong(hang.ToString(), x.BienSo, x.LoaiXe, x.GheDaBan.ToString(),
                 x.TongGhe.ToString(), PhanTram(x.TiLe));
        }
        sb.AppendLine();

        /* --- 5. Vận hành --- */
        TieuDe("5. SỐ LIỆU VẬN HÀNH");
        Dong("Chỉ số", "Giá trị");
        Dong("Đơn huỷ tháng này", vanHanh.DonHuyThangNay.ToString());
        Dong("Tổng đơn tháng này", vanHanh.TongDonThangNay.ToString());
        Dong("Tỷ lệ huỷ (%)", PhanTram(vanHanh.TiLeHuy));
        Dong("Đơn chờ thanh toán", vanHanh.DonChoThanhToan.ToString());
        Dong("Vé chưa thanh toán", vanHanh.VeChuaThanhToan.ToString());
        Dong("Chuyến đã hoàn thành", vanHanh.ChuyenHoanThanh.ToString());
        Dong("Chuyến sắp chạy", vanHanh.ChuyenSapChay.ToString());
        sb.AppendLine();
        TieuDe("Ghi chú: số liệu lấy từ database của hệ thống tại thời điểm xuất.");

        await _audit.GhiAsync("XuatBaoCao", "BaoCao",
            $"Năm {y} · 5 mục: tổng quan, doanh thu, top tuyến, top xe, vận hành", ct);

        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();

        return File(bytes, "text/csv; charset=utf-8",
            $"bao-cao-tong-hop-{MuiGio.Now:yyyyMMdd-HHmm}.csv");
    }

    [HttpPost("don-hang/{id:int}/huy")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyDon(int id, string? lyDo, CancellationToken ct)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.KhachHang)
            .Include(x => x.Chuyen)
            .FirstOrDefaultAsync(x => x.MaDatCho == id, ct);

        if (don is null)
        {
            TempData["Loi"] = "Không tìm thấy đơn hàng.";
            return RedirectToAction(nameof(DonHang));
        }

        /* Chặn ở SERVER, không chỉ ẩn nút trên giao diện: hủy đơn đã chạy rồi
           hoàn 100% là lỗ hổng tiền — khách đi xong vẫn được trả lại tiền. */
        var daKhoiHanh = don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh) <= MuiGio.Now;

        if (daKhoiHanh && don.TrangThai == 1)
        {
            TempData["Loi"] =
                $"Chuyến đã khởi hành ({don.Chuyen.GioKhoiHanh:HH\\:mm} {don.Chuyen.NgayDi:dd/MM}): " +
                "không thể hủy đơn đã thanh toán và hoàn 100%. Nếu cần bù trừ, xử lý hoàn tay ngoài hệ thống.";
            return RedirectToAction(nameof(DonHang));
        }

        var lyDoHuy = string.IsNullOrWhiteSpace(lyDo) ? "Quản trị hủy đơn" : lyDo.Trim();

        var kq = await _booking.HuyDonAdminAsync(id, lyDoHuy, hoanToanPhan: true, ct);

        var thongDiep = kq.ThongDiep;

        if (kq.Ok && kq.CanHoanTien)
        {
            var hoan = await _payment.HoanTienAsync(id, HttpContext.LayIp(), ct);

            thongDiep = hoan.Ok
                ? $"{kq.ThongDiep} Cổng thanh toán đã xác nhận hoàn tiền."
                : $"{kq.ThongDiep} Cổng chưa xác nhận hoàn tiền ({hoan.ThongDiep}); cần xử lý thủ công.";
        }

        if (kq.Ok)
        {
            await _audit.GhiAsync("HuyDon", $"DatCho:{id}",
                $"hoàn {kq.SoTienHoan:N0}đ ({kq.PhanTram}%) · {lyDoHuy}", ct);

            // Email vào hàng đợi để không chặn request; dùng đúng lý do admin nhập
            if (!string.IsNullOrWhiteSpace(don.KhachHang.Email))
            {
                await _emailQueue.EnqueueHuyAsync(new HuyEmailModel(
                    don.KhachHang.Email, don.KhachHang.HoTen, don.MaCode,
                    kq.SoTienHoan, lyDoHuy), ct);
            }
        }

        TempData[kq.Ok ? "ThongBao" : "Loi"] = thongDiep;
        return RedirectToAction(nameof(DonHang));
    }

    /// <summary>
    /// Hủy toàn bộ đơn còn sống của một chuyến, hoàn 100% cho đơn đã thu, và
    /// đưa email báo khách vào hàng đợi (không chặn request).
    ///
    /// <para>
    /// Luôn chạy với <see cref="CancellationToken.None"/>: đây là công việc đã
    /// bắt đầu và có tác động tiền tệ, không được bỏ dở vì trình duyệt đóng.
    /// </para>
    ///
    /// <para>Trả về cả danh sách đơn thất bại để màn hình báo cho admin biết.</para>
    /// </summary>
    private async Task<(int SoDon, decimal SoHoan, List<string> Loi)>
        HuyToanBoDonCuaChuyenAsync(int maChuyen, string lyDo)
    {
        var ct = CancellationToken.None;

        var dsDon = await _db.DatChos.AsNoTracking()
            .Where(x => x.MaChuyen == maChuyen && (x.TrangThai == 0 || x.TrangThai == 1))
            .OrderBy(x => x.MaDatCho)
            .Select(x => new { x.MaDatCho, x.MaCode })
            .ToListAsync(ct);

        var soDon = 0;
        decimal soHoan = 0;
        var loi = new List<string>();

        foreach (var d in dsDon)
        {
            /* Đơn có thể vừa đổi trạng thái (khách thanh toán xong đúng lúc admin
               hủy chuyến). Thử lại vài lần thay vì bỏ qua im lặng — bỏ qua nghĩa
               là khách đã trả tiền mà chuyến không còn. */
            KetQuaHuyDon kq = default!;
            for (var lan = 1; lan <= 3; lan++)
            {
                kq = await _booking.HuyDonAdminAsync(d.MaDatCho, lyDo, hoanToanPhan: true, ct);
                if (kq.Ok || !kq.ThongDiep.Contains("vừa được thay đổi", StringComparison.Ordinal))
                    break;

                await Task.Delay(200 * lan, ct);
            }

            if (!kq.Ok)
            {
                loi.Add($"{d.MaCode} ({kq.ThongDiep})");
                _db.ChangeTracker.Clear();
                continue;
            }

            soDon++;
            soHoan += kq.SoTienHoan;

            if (kq.CanHoanTien)
            {
                var hoan = await _payment.HoanTienAsync(d.MaDatCho, HttpContext.LayIp(), ct);

                if (!hoan.Ok)
                    loi.Add($"{d.MaCode} (cổng chưa xác nhận hoàn {kq.SoTienHoan:N0}đ)");
            }

            await _audit.GhiAsync("HuyDon", $"DatCho:{d.MaDatCho}",
                $"hủy theo chuyến · hoàn {kq.SoTienHoan:N0}đ · {lyDo}", ct);

            var don = await _db.DatChos.AsNoTracking()
                .Include(x => x.KhachHang)
                .FirstOrDefaultAsync(x => x.MaDatCho == d.MaDatCho, ct);

            if (don is not null && !string.IsNullOrWhiteSpace(don.KhachHang.Email))
            {
                await _emailQueue.EnqueueHuyAsync(new HuyEmailModel(
                    don.KhachHang.Email!, don.KhachHang.HoTen, don.MaCode,
                    kq.SoTienHoan, lyDo), ct);
            }

            _db.ChangeTracker.Clear();
        }

        return (soDon, soHoan, loi);
    }

    /* ==================== NHÂN VIÊN SOÁT VÉ ==================== */

    /// <summary>
    /// Quản lý tài khoản nhân viên soát vé. Chỉ quản trị mới vào được; nhân viên
    /// soát vé không tự tạo được tài khoản cho nhau.
    /// </summary>
    [HttpGet("nhan-vien")]
    public async Task<IActionResult> NhanVien(CancellationToken ct)
    {
        var ds = await _nhanVien.DanhSachAsync(ct);

        // Số đơn mỗi nhân viên đã thu tiền mặt (30 ngày) để biết ai đang hoạt động
        var tuNgay = MuiGio.Today.AddDays(-30);
        var thongKe = await _db.ThanhToans.AsNoTracking()
            .Where(t => t.PhuongThuc == "TAIXE" && t.TrangThai == 1 && t.ThoiGianTT >= tuNgay)
            .GroupBy(t => t.DatCho.NguoiThuTien)
            .Select(g => new { NguoiThu = g.Key, SoDon = g.Count(), TongTien = g.Sum(x => x.SoTien) })
            .ToListAsync(ct);

        ViewBag.ThongKe = thongKe
            .Where(x => !string.IsNullOrWhiteSpace(x.NguoiThu))
            .ToDictionary(x => x.NguoiThu!, x => (x.SoDon, x.TongTien));

        return View(ds);
    }

    [HttpPost("nhan-vien/tao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoNhanVien(NhanVienFormVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Loi"] = string.Join(" ", ModelState.Values
                .SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(NhanVien));
        }

        var (ok, loi) = await _nhanVien.TaoAsync(vm.TenDangNhap, vm.HoTen, vm.SoDienThoai,
                                                 vm.MatKhau, ct);

        if (!ok)
        {
            TempData["Loi"] = loi;
            return RedirectToAction(nameof(NhanVien));
        }

        await _audit.GhiAsync("ThemNhanVien", $"NhanVien:{vm.TenDangNhap.ToLowerInvariant()}",
            $"{vm.HoTen} · tài khoản soát vé", ct);

        TempData["ThongBao"] = $"Đã tạo tài khoản soát vé cho {vm.HoTen}.";
        return RedirectToAction(nameof(NhanVien));
    }

    [HttpPost("nhan-vien/{id:int}/dat-lai-mat-khau")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DatLaiMatKhauNhanVien(int id, DatLaiMatKhauVm vm,
                                                           CancellationToken ct)
    {
        var (ok, loi) = await _nhanVien.DatLaiMatKhauAsync(id, vm.MatKhau, ct);

        if (!ok)
        {
            TempData["Loi"] = loi;
            return RedirectToAction(nameof(NhanVien));
        }

        await _audit.GhiAsync("DatLaiMatKhauNhanVien", $"NhanVien:{id}", null, ct);

        TempData["ThongBao"] = "Đã đặt lại mật khẩu và mở khóa tài khoản.";
        return RedirectToAction(nameof(NhanVien));
    }

    [HttpPost("nhan-vien/{id:int}/doi-trang-thai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiTrangThaiNhanVien(int id, CancellationToken ct)
    {
        var (ok, loi) = await _nhanVien.DoiTrangThaiAsync(id, ct);

        if (!ok)
        {
            TempData["Loi"] = loi;
            return RedirectToAction(nameof(NhanVien));
        }

        await _audit.GhiAsync("DoiTrangThaiNhanVien", $"NhanVien:{id}", null, ct);

        TempData["ThongBao"] = "Đã cập nhật trạng thái tài khoản nhân viên.";
        return RedirectToAction(nameof(NhanVien));
    }

    /* ==================== TIỆN ÍCH ==================== */

    private async Task<ChuyenXeFormVm> DungFormAsync(ChuyenXeFormVm? vm, CancellationToken ct)
    {
        vm ??= new ChuyenXeFormVm();

        vm.DanhSachTuyen = await _db.TuyenXes.AsNoTracking()
            .Include(t => t.BenDi)
            .Include(t => t.BenDen)
            .Where(t => t.TrangThai == 1)
            .OrderBy(t => t.TenTuyen)
            .ToListAsync(ct);

        vm.DanhSachXe = await _db.Xes.AsNoTracking()
            .Include(x => x.NhaXe)
            .Where(x => x.TrangThai == 1)
            .OrderBy(x => x.BienSo)
            .ToListAsync(ct);

        ViewBag.PhuThuVip = await LayCauHinhDecimalAsync("PhuThuVip", 0, ct);
        return vm;
    }

    private async Task<TuyenFormVm> DungFormTuyenAsync(TuyenFormVm? vm, CancellationToken ct)
    {
        vm ??= new TuyenFormVm();

        vm.DanhSachBen = await _db.BenXes.AsNoTracking()
            .Where(b => b.TrangThai == 1)
            .OrderBy(b => b.TinhThanh).ThenBy(b => b.TenBen)
            .ToListAsync(ct);

        if (vm.MaTuyen is { } id)
            vm.CoChuyenSapChay = await _db.ChuyenXes.AnyAsync(c =>
                c.MaTuyen == id && c.TrangThai != 0 &&
                c.NgayDi >= DateOnly.FromDateTime(MuiGio.Today), ct);

        return vm;
    }

    private async Task KiemTraTuyenAsync(TuyenFormVm vm, int? id, CancellationToken ct)
    {
        if (vm.MaBenDi == vm.MaBenDen)
            ModelState.AddModelError(nameof(vm.MaBenDen), "Bến đến phải khác bến đi.");

        var trung = await _db.TuyenXes.AnyAsync(t =>
            t.MaCode == vm.MaCode && t.MaTuyen != (id ?? 0), ct);

        if (trung)
            ModelState.AddModelError(nameof(vm.MaCode), "Mã tuyến đã tồn tại.");

        if (string.IsNullOrWhiteSpace(vm.TenTuyen))
        {
            var ben = await _db.BenXes.AsNoTracking()
                .Where(b => b.MaBen == vm.MaBenDi || b.MaBen == vm.MaBenDen)
                .ToListAsync(ct);

            var di = ben.FirstOrDefault(b => b.MaBen == vm.MaBenDi);
            var den = ben.FirstOrDefault(b => b.MaBen == vm.MaBenDen);

            if (di is not null && den is not null)
                vm.TenTuyen = $"{di.TenBen} - {den.TenBen}";
            else
                ModelState.AddModelError(nameof(vm.TenTuyen), "Chọn bến đi và bến đến.");
        }

        if (vm.GiaVeCoBan <= 0)
            ModelState.AddModelError(nameof(vm.GiaVeCoBan), "Giá vé phải lớn hơn 0.");
    }

    private async Task KiemTraNhaXeAsync(NhaXeFormVm vm, int? id, CancellationToken ct)
    {
        var trung = await _db.NhaXes.AnyAsync(n =>
            n.MaCode == vm.MaCode && n.MaNhaXe != (id ?? 0), ct);

        if (trung)
            ModelState.AddModelError(nameof(vm.MaCode), "Mã nhà xe đã tồn tại.");
    }

    private async Task KiemTraXeAsync(XeFormVm vm, int? id, CancellationToken ct)
    {
        var trung = await _db.Xes.AnyAsync(x =>
            x.BienSo == vm.BienSo && x.MaXe != (id ?? 0), ct);

        if (trung)
            ModelState.AddModelError(nameof(vm.BienSo), "Biển số đã tồn tại.");

        if (vm.VipMoiTang > SoGheMoiTang(vm.SoGhe, vm.SoTang))
            ModelState.AddModelError(nameof(vm.VipMoiTang),
                "Số ghế VIP mỗi tầng không được vượt số ghế mỗi tầng.");
    }

    /// <summary>
    /// Số ghế mỗi tầng — làm tròn LÊN. Dùng chung cho <see cref="TaoGhe"/> và
    /// bước kiểm tra, trước đây một bên chia nguyên một bên làm tròn nên lệch nhau
    /// khi số ghế không chia hết cho số tầng (VD 45 ghế / 2 tầng: 23 vs 22).
    /// </summary>
    private static int SoGheMoiTang(short soGhe, byte soTang)
        => (int)Math.Ceiling(soGhe / (double)Math.Max((int)soTang, 1));

    private async Task<XeFormVm> DungFormXeAsync(XeFormVm? vm, CancellationToken ct)
    {
        vm ??= new XeFormVm();

        vm.DanhSachNhaXe = await _db.NhaXes.AsNoTracking()
            .Where(n => n.TrangThai == 1)
            .OrderBy(n => n.TenNhaXe)
            .ToListAsync(ct);

        if (vm.MaXe is { } id)
        {
            vm.DanhSachGhe = await _db.Ghes.AsNoTracking()
                .Where(g => g.MaXe == id)
                .OrderBy(g => g.Tang).ThenBy(g => g.ViTri)
                .ToListAsync(ct);

            vm.CoChuyen = await _db.ChuyenXes.AnyAsync(c => c.MaXe == id, ct);
        }

        return vm;
    }

    private static List<Ghe> TaoGhe(int maXe, short soGhe, byte soTang, byte vipMoiTang)
    {
        var ds = new List<Ghe>();
        var moiTang = SoGheMoiTang(soGhe, soTang);
        var conLai = (int)soGhe;

        for (var tang = 1; tang <= soTang && conLai > 0; tang++)
        {
            var soGheTang = Math.Min(moiTang, conLai);

            for (var viTri = 1; viTri <= soGheTang; viTri++)
            {
                ds.Add(new Ghe
                {
                    MaXe = maXe,
                    SoGhe = $"{(char)('A' + tang - 1)}{viTri:00}",
                    Tang = (byte)tang,
                    ViTri = (short)viTri,
                    LoaiGhe = (byte)(viTri <= vipMoiTang ? 2 : 1)
                });
            }

            conLai -= soGheTang;
        }

        return ds;
    }

    /// <summary>
    /// Lưu ảnh nhà xe: giới hạn 2MB, nhận diện nội dung thật (JPG/PNG/WebP),
    /// tên tệp sinh từ slug của mã nhà xe nên không thể chứa <c>..\</c> hay
    /// đường dẫn tuyệt đối.
    /// </summary>
    private async Task LuuAnhNhaXeAsync(NhaXeFormVm vm, CancellationToken ct)
    {
        if (vm.AnhFile is not { Length: > 0 }) return;

        if (vm.AnhFile.Length > AnhHelper.KichThuocToiDa)
        {
            ModelState.AddModelError(nameof(vm.AnhFile), "Ảnh tối đa 2MB.");
            return;
        }

        (byte[] NoiDung, string DinhDang)? anh;
        await using (var src = vm.AnhFile.OpenReadStream())
            anh = await AnhHelper.DocVaNhanDienAsync(src, ct);

        if (anh is null)
        {
            ModelState.AddModelError(nameof(vm.AnhFile),
                "Tệp không phải ảnh JPG, PNG hoặc WebP hợp lệ.");
            return;
        }

        var thuMuc = Path.Combine(_env.WebRootPath, "images", "nhaxe");
        Directory.CreateDirectory(thuMuc);

        // Slug chỉ giữ [a-z0-9-] -> không thể thoát khỏi thư mục ảnh
        var ten = $"{AnhHelper.Slug(vm.MaCode, "nhaxe")}-{Guid.NewGuid():N}.{anh.Value.DinhDang}";
        await System.IO.File.WriteAllBytesAsync(
            Path.Combine(thuMuc, ten), anh.Value.NoiDung, ct);

        vm.AnhUrl = $"/images/nhaxe/{ten}";
    }

    /// <summary>Xóa ảnh nhà xe cũ (chỉ trong thư mục ảnh của ứng dụng).</summary>
    private void XoaAnhNhaXeCu(string? duongDan)
    {
        if (string.IsNullOrWhiteSpace(duongDan) ||
            !duongDan.StartsWith("/images/nhaxe/", StringComparison.OrdinalIgnoreCase))
            return;

        var file = Path.Combine(_env.WebRootPath,
            duongDan.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

        try
        {
            if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
        }
        catch (IOException)
        {
            // Tệp đang được đọc bởi request khác — bỏ qua, không chặn nghiệp vụ.
        }
    }

    private static string? KiemTraVung(TuyenXe tuyen, Xe xe)
    {
        var tinhXe = ChuanHoaTinh(xe.NhaXe?.TinhThanh);
        var tinhDi = ChuanHoaTinh(tuyen.BenDi?.TinhThanh);
        var tinhDen = ChuanHoaTinh(tuyen.BenDen?.TinhThanh);

        if (tinhXe.Length == 0 || (tinhDi.Length == 0 && tinhDen.Length == 0))
            return null;

        // Nhà xe ở MỘT TRONG HAI đầu tuyến đều hợp lệ (xe chạy chiều về).
        var khop =
            (tinhDi.Length > 0 && string.Equals(tinhXe, tinhDi, StringComparison.OrdinalIgnoreCase)) ||
            (tinhDen.Length > 0 && string.Equals(tinhXe, tinhDen, StringComparison.OrdinalIgnoreCase));

        return khop
            ? null
            : $"Xe {xe.BienSo} thuộc {tinhXe}, không phù hợp tuyến {tinhDi} – {tinhDen}.";
    }

    /// <summary>
    /// Chuẩn hóa Unicode về dạng dựng sẵn (NFC) trước khi so sánh tỉnh/thành.
    /// Dữ liệu seed cũ lưu dạng NFD (ô = o + dấu mũ) nên LEN lệch và
    /// string.Equals ordinal sẽ báo sai dù nhìn giống hệt.
    /// </summary>
    private static string ChuanHoaTinh(string? s)
        => string.IsNullOrWhiteSpace(s)
            ? ""
            : s.Normalize(NormalizationForm.FormC).Trim();

    private static bool KhacVung(string? tinhNhaXe, string? tinhDi, string? tinhDen)
    {
        var xe = ChuanHoaTinh(tinhNhaXe);
        var di = ChuanHoaTinh(tinhDi);
        var den = ChuanHoaTinh(tinhDen);

        if (xe.Length == 0 || (di.Length == 0 && den.Length == 0))
            return false;

        return !(string.Equals(xe, di, StringComparison.OrdinalIgnoreCase)
                 || string.Equals(xe, den, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<string?> LayCauHinhAsync(string khoa, CancellationToken ct)
        => await _db.CauHinhs.AsNoTracking()
            .Where(x => x.Khoa == khoa)
            .Select(x => x.GiaTri)
            .FirstOrDefaultAsync(ct);

    private async Task<decimal> LayCauHinhDecimalAsync(string khoa, decimal macDinh,
                                                       CancellationToken ct)
    {
        var raw = await LayCauHinhAsync(khoa, ct);
        return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var v)
            ? v : macDinh;
    }

    private async Task<int> LayCauHinhIntAsync(string khoa, int macDinh, CancellationToken ct)
    {
        var raw = await LayCauHinhAsync(khoa, ct);
        return int.TryParse(raw, out var v) ? v : macDinh;
    }

    private async Task LuuCauHinhAsync(string khoa, string giaTri, CancellationToken ct)
    {
        var row = await _db.CauHinhs.FirstOrDefaultAsync(x => x.Khoa == khoa, ct);

        if (row is null)
            _db.CauHinhs.Add(new CauHinh { Khoa = khoa, GiaTri = giaTri });
        else
            row.GiaTri = giaTri;
    }

    private static bool ThuGio(string raw, out TimeOnly gio)
        => TimeOnly.TryParseExact(raw, "HH:mm", CultureInfo.InvariantCulture,
               DateTimeStyles.None, out gio)
           || TimeOnly.TryParse(raw, out gio);

    /// <summary>
    /// Xuất CSV an toàn: ngoài việc bọc nháy kép, phải vô hiệu hóa công thức.
    /// Excel chạy mọi ô bắt đầu bằng <c>= + - @</c> (và tab/CR) — họ tên khách
    /// do khách tự nhập nên có thể là <c>=HYPERLINK(...)</c> hoặc <c>=cmd|...</c>.
    /// Thêm dấu nháy đơn ở đầu để Excel coi là văn bản.
    /// </summary>
    /* Phần trăm cho tệp CSV: dùng DẤU PHẨY thập phân (vi-VN).
       Excel bản tiếng Việt hiểu "." là dấu ngăn nghìn, nên "19.21" sẽ thành
       1921 — sai mà không báo. Dùng "," thì nếu Excel là bản Anh nó chỉ hiện
       thành text, vẫn đọc được. Thà hiện text còn hơn ra số sai. */
    private static string PhanTram(double v) => v.ToString("0.##", CultureInfo.GetCultureInfo("vi-VN"));

    /// <summary>Số tiền cho tệp CSV: số nguyên trần, không ngăn nghìn.</summary>
    private static string SoTien(decimal v) => v.ToString("0", CultureInfo.InvariantCulture);

    private static string Csv(string? value)
    {
        var v = value ?? "";

        if (v.Length > 0 && "=+-@\t\r".Contains(v[0]))
            v = "'" + v;

        return $"\"{v.Replace("\"", "\"\"")}\"";
    }

    /// <summary>
    /// Lỗi trùng khóa duy nhất (2601 = unique index, 2627 = unique constraint).
    /// </summary>
    private static bool LaLoiTrungKhoa(DbUpdateException ex)
        => ex.InnerException is SqlException sql && sql.Number is 2601 or 2627;

    /// <summary>
    /// Tên index/ràng buộc bị vi phạm, đọc từ thông điệp SQL Server:
    /// 2601 "... with unique index 'UQ_Xe_BienSo'" / 2627 "UNIQUE KEY constraint 'UQ_...'".
    /// </summary>
    private static string? TenRangBuocTrung(DbUpdateException ex)
    {
        if (ex.InnerException is not SqlException sql) return null;

        var m = Regex.Match(sql.Message, @"'([A-Za-z0-9_\.]+)'");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// Dịch lỗi trùng khóa sang thông báo đúng đối tượng. Trước đây mọi lỗi trùng
    /// khóa đều bị báo "Biển số đã tồn tại", kể cả khi trùng index ghế.
    /// </summary>
    private static string ThongDiepTrungKhoa(DbUpdateException ex, string macDinh)
    {
        var ten = TenRangBuocTrung(ex);
        if (ten is null) return macDinh;

        if (ten.Contains("BienSo", StringComparison.OrdinalIgnoreCase))
            return "Biển số xe đã tồn tại.";

        if (ten.Contains("TuyenXe", StringComparison.OrdinalIgnoreCase))
            return "Mã tuyến đã tồn tại.";

        if (ten.Contains("NhaXe", StringComparison.OrdinalIgnoreCase))
            return "Mã nhà xe đã tồn tại.";

        if (ten.Contains("DatCho", StringComparison.OrdinalIgnoreCase))
            return "Mã đơn bị trùng, vui lòng thử lại.";

        if (ten.Contains("Ghe", StringComparison.OrdinalIgnoreCase))
            return "Sơ đồ ghế bị trùng — kiểm tra lại số ghế và số tầng.";

        if (ten.Contains("ChuyenXe", StringComparison.OrdinalIgnoreCase))
            return "Đã tồn tại chuyến cùng tuyến / xe / ngày / giờ khởi hành.";

        return $"{macDinh} (ràng buộc: {ten})";
    }

    private static string NhanTrangThaiDon(byte trangThai) => trangThai switch
    {
        TrangThaiDon.DaThanhToan => "Đã thanh toán",
        TrangThaiDon.DaHuy => "Đã hủy",
        TrangThaiDon.HetHan => "Hết hạn",
        TrangThaiDon.ChoThuTaiXe => "Chưa thu (tại xe)",
        TrangThaiDon.KhongDen => "Không đến",
        _ => "Chờ thanh toán"
    };
}

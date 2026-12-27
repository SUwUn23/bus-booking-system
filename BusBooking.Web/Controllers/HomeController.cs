using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Controllers;

public class HomeController : Controller
{
    private readonly IChuyenXeService _chuyenXe;
    private readonly AppDbContext _db;

    public HomeController(IChuyenXeService chuyenXe, AppDbContext db)
    {
        _chuyenXe = chuyenXe;
        _db = db;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.DanhSachBen = await _chuyenXe.LayDanhSachBenAsync(ct);
        ViewBag.TuyenNoiBat = await _chuyenXe.TuyenNoiBatAsync(8, ct);
        ViewBag.NhaXe = await _chuyenXe.NhaXeNoiBatAsync(8, ct);
        ViewBag.BenXeNoiBat = await _chuyenXe.BenXeNoiBatAsync(8, ct);

        /* 5 đánh giá mới nhất để hiển thị ở trang chủ.
           Lấy dư 40 dòng rồi lọc nội dung không phù hợp ở bộ nhớ: đánh giá là
           nội dung công khai, một câu 5 sao kèm lời lăng mạ vừa làm hỏng điểm
           nhà xe vừa là thứ đầu tiên khách mới nhìn thấy. */
        var ungVien = await _db.DanhGias.AsNoTracking()
            .Include(d => d.KhachHang)
            .Include(d => d.NhaXe)
            .Where(d => d.TrangThai == 1)
            .OrderByDescending(d => d.NgayTao)
            .Take(40)
            .ToListAsync(ct);

        /* Mỗi khách chỉ hiện MỘT đánh giá, và chỉ 3 thẻ: trước đây lấy 5 thẻ nên
           cùng một người xuất hiện 3 lần, cùng ngày, cùng nhà xe — phần xây dựng
           niềm tin lại đọc như dàn dựng. Ba thẻ cũng cho câu đọc được ở bề rộng
           thật, thay vì 5 cột mỗi dòng chỉ ~25 ký tự. */
        ViewBag.DanhGiaMoi = ungVien
            .Where(d => !NoiDungGuard.CoTuTuc(d.BinhLuan))
            .GroupBy(d => d.MaKhachHang)
            .Select(g => g.OrderByDescending(d => d.NgayTao).First())
            .OrderByDescending(d => d.NgayTao)
            .Take(3)
            .ToList();

        return View(new TimKiemVm { NgayDi = MuiGio.Today });
    }

    /// <summary>
    /// Trang lỗi 500. Trước đây là <c>View()</c> — nhưng KHÔNG có
    /// Views/Home/Error.cshtml, nên chính trang lỗi lại ném lỗi view-not-found
    /// rồi mới rơi xuống TrangLoi. Trỏ thẳng vào TrangLoi cho đúng ý định, và
    /// để mọi lỗi đều dùng chung một khung với trang 404/403.
    /// </summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        ViewData["Ma"] = 500;
        return View("TrangLoi");
    }

    /// <summary>
    /// Trang cho các mã trạng thái lỗi (404, 403, 400...). Được gọi qua
    /// <c>UseStatusCodePagesWithReExecute</c> nên KHÔNG tự đổi mã trạng thái —
    /// middleware giữ nguyên mã gốc, ở đây chỉ chọn câu chữ cho phù hợp.
    /// </summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult TrangLoi(int ma = 0)
    {
        ViewData["Ma"] = ma;
        return View();
    }
}

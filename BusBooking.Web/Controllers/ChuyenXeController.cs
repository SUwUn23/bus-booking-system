using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BusBooking.Web.Controllers;

[Route("chuyen-xe")]
public class ChuyenXeController : Controller
{
    private readonly IChuyenXeService _chuyenXe;

    public ChuyenXeController(IChuyenXeService chuyenXe) => _chuyenXe = chuyenXe;

    /* GET /chuyen-xe?maBenDi=1&maBenDen=2&ngayDi=2026-10-25&sapXep=gia-tang&nhaXe=1&gioDi=sang */
    [HttpGet("")]
    public async Task<IActionResult> TimKiem(
        int? maBenDi, int? maBenDen, DateTime? ngayDi,
        string? sapXep, int[]? nhaXe, string? gioDi,
        decimal? giaMin, decimal? giaMax, decimal? danhGia,
        CancellationToken ct)
    {
        var vm = new TimKiemVm
        {
            MaBenDi = maBenDi,
            MaBenDen = maBenDen,
            NgayDi = ngayDi ?? MuiGio.Today,
            SapXep = string.IsNullOrWhiteSpace(sapXep) ? "mac-dinh" : sapXep,
            NhaXe = nhaXe?.ToList() ?? new List<int>(),
            GioDi = string.IsNullOrWhiteSpace(gioDi) ? null : gioDi,
            GiaMin = giaMin,
            GiaMax = giaMax,
            DanhGiaMin = danhGia,
            DanhSachBen = await _chuyenXe.LayDanhSachBenAsync(ct)
        };

        // Người dùng bấm vào một bến xe ở trang chủ: chỉ có điểm đi, chưa chọn điểm đến.
        // Gợi ý các bến đến có tuyến để họ chọn nhanh thay vì mở dropdown.
        if (maBenDi is > 0 && maBenDen is not > 0)
        {
            vm.BenDiemDen = await _chuyenXe.BenXeDenTuAsync(maBenDi.Value, ct);
        }

        if (maBenDi is > 0 && maBenDen is > 0)
        {
            if (maBenDi == maBenDen)
            {
                ModelState.AddModelError(string.Empty, "Điểm đi và điểm đến không được trùng nhau.");
            }
            else if (vm.NgayDi.Date < MuiGio.Today)
            {
                ModelState.AddModelError(string.Empty, "Ngày đi không được ở quá khứ.");
            }
            else
            {
                vm.KetQua = await _chuyenXe.TimChuyenAsync(new TieuChiTimKiem(
                    maBenDi.Value,
                    maBenDen.Value,
                    DateOnly.FromDateTime(vm.NgayDi),
                    vm.SapXep,
                    vm.NhaXe.Count > 0 ? vm.NhaXe : null,
                    vm.GioDi,
                    vm.GiaMin,
                    vm.GiaMax,
                    vm.DanhGiaMin), ct);

                vm.DaTimKiem = true;

                /* Tuyến trống và chưa bật bộ lọc: dò 3 ngày kế tiếp để gợi ý một
                   ngày có chuyến thật. Trước đây màn hình rỗng chỉ có nút "Xóa bộ
                   lọc" — nhưng không có lọc nào để xóa nên nó tải lại đúng trang
                   trống đó. */
                if (vm.KetQua.KetQua.Count == 0 && !vm.CoLoc)
                {
                    for (var i = 1; i <= 3; i++)
                    {
                        var ngay = vm.NgayDi.Date.AddDays(i);
                        var kqNgay = await _chuyenXe.TimChuyenAsync(
                            new TieuChiTimKiem(maBenDi.Value, maBenDen.Value,
                                               DateOnly.FromDateTime(ngay)), ct);

                        if (kqNgay.KetQua.Count == 0) continue;

                        vm.NgayGoiY.Add(new NgayGoiYVm(
                            DateOnly.FromDateTime(ngay),
                            kqNgay.KetQua.Count,
                            kqNgay.KetQua.Sum(x => x.GheTrong)));
                    }
                }
            }
        }

        return View(vm);
    }

    /* GET /chuyen-xe/5/so-do-ghe
       Không bắt buộc đăng nhập: khách vãng lai phải xem được sơ đồ ghế và giá trước
       khi quyết định. Trước đây [Authorize] ở đây chặn đúng cú click có ý định cao
       nhất trong phễu và ném khách về trang đăng nhập, mất luôn chuyến đang xem.
       Việc giữ chỗ (POST /dat-ve/giu-cho) mới là chỗ cần đăng nhập. */
    [HttpGet("{maChuyen:int}/so-do-ghe")]
    public async Task<IActionResult> SoDoGhe(int maChuyen, CancellationToken ct)
    {
        // Tài khoản quản trị/soát vé không phải khách hàng -> không đi tiếp vào luồng đặt vé
        if (User.Identity?.IsAuthenticated == true && User.MaKhachHang() is null)
        {
            /* Người dùng nội bộ không đặt vé được. Đưa thẳng về khu của họ thay vì
               qua /dang-nhap kèm ReturnUrl — nếu không sẽ lặp chuyển hướng. */
            if (User.IsInRole(VaiTro.QuanTri) || User.IsInRole(VaiTro.SoatVe))
            {
                TempData["Loi"] = "Tài khoản quản trị/soát vé không dùng chức năng đặt vé của khách hàng.";
                return Redirect(User.IsInRole(VaiTro.QuanTri) ? "/admin" : "/soat-ve");
            }

            TempData["Loi"] = "Vui lòng đăng nhập bằng tài khoản khách hàng để đặt vé.";
            return RedirectToAction("DangNhap", "TaiKhoan",
                new { returnUrl = $"/chuyen-xe/{maChuyen}/so-do-ghe" });
        }

        var soDo = await _chuyenXe.LaySoDoGheAsync(maChuyen, ct);
        if (soDo is null) return NotFound($"Không tìm thấy chuyến xe #{maChuyen}.");

        return View(soDo);
    }

    /* GET /chuyen-xe/5/so-do-ghe/json - dùng cho polling cập nhật trạng thái ghế.
       Không đòi đăng nhập: chỉ trả trạng thái ghế, và sơ đồ phải đồng bộ được với
       khách vãng lai nữa, nếu không họ thấy dữ liệu cũ. */
    [HttpGet("{maChuyen:int}/so-do-ghe/json")]
    public async Task<IActionResult> SoDoGheJson(int maChuyen, CancellationToken ct)
    {
        var soDo = await _chuyenXe.LaySoDoGheAsync(maChuyen, ct);
        if (soDo is null) return NotFound();

        return Json(new
        {
            soDo.MaChuyen,
            soGheTrong = soDo.SoGheTrong,
            ghe = soDo.DanhSachGhe.Select(g => new { g.MaGhe, g.SoGhe, g.TrangThai, g.GiaVe })
        });
    }
}

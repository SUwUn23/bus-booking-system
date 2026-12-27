using BusBooking.Web.Services;
using System.ComponentModel.DataAnnotations;

namespace BusBooking.Web.Models;

/* ============================ TÌM KIẾM / SƠ ĐỒ GHẾ ============================ */

public sealed record BenXeDto(int MaBen, string TenBen, string TinhThanh);

/// <summary>Tham số cho partial _DatePicker (ô chọn ngày có nút Hôm nay / Ngày mai).</summary>
public sealed record DatePickerVm(
    string Id,
    string Name,
    DateTime Value,
    string Label = "Ngày đi",
    bool AutoSubmit = false);

/* ChuyenXeDto / NhaXeDto nằm trong BusBooking.Web.Services (ChuyenXeService.cs)
   vì chúng gắn với kết quả truy vấn, không phải view model thuần. */

public sealed record GheDto(
    int MaGhe, string SoGhe, byte Tang, short ViTri, byte LoaiGhe,
    decimal GiaVe, byte TrangThai);

public sealed record SoDoGheVm(
    int MaChuyen,
    string TenTuyen,
    string DiemDi,
    string DiemDen,
    DateOnly NgayDi,
    TimeOnly GioKhoiHanh,
    string LoaiXe,
    string BienSo,
    decimal GiaVeCoBan,
    IReadOnlyList<GheDto> DanhSachGhe)
{
    public int SoGheTrong => DanhSachGhe.Count(x => x.TrangThai == 0);
    public int SoTang => DanhSachGhe.Count == 0 ? 1 : DanhSachGhe.Max(x => x.Tang);
}

/// <summary>Một ngày gần nhất có chuyến — dùng cho gợi ý khi tuyến trống.</summary>
public sealed record NgayGoiYVm(DateOnly Ngay, int SoChuyen, int SoGheTrong);

public class TimKiemVm
{
    [Display(Name = "Điểm đi")] public int? MaBenDi { get; set; }
    [Display(Name = "Điểm đến")] public int? MaBenDen { get; set; }
    [DataType(DataType.Date)] public DateTime NgayDi { get; set; } = MuiGio.Today;

    /* Bộ lọc + sắp xếp (giữ nguyên trạng thái khi render lại) */
    public string SapXep { get; set; } = "mac-dinh";
    public List<int> NhaXe { get; set; } = new();
    public string? GioDi { get; set; }
    public decimal? GiaMin { get; set; }
    public decimal? GiaMax { get; set; }
    public decimal? DanhGiaMin { get; set; }

    public IReadOnlyList<BenXeDto> DanhSachBen { get; set; } = Array.Empty<BenXeDto>();
    public IReadOnlyList<BenXeDenDto> BenDiemDen { get; set; } = Array.Empty<BenXeDenDto>();
    public KetQuaTimKiemVm? KetQua { get; set; }
    public bool DaTimKiem { get; set; }

    /* Khi tuyến không có chuyến nào: 3 ngày kế tiếp có chuyến, để nút "đổi ngày"
       dẫn tới một kết quả thật thay vì tải lại đúng trang trống. */
    public List<NgayGoiYVm> NgayGoiY { get; set; } = new();

    public string TenDiemDi => DanhSachBen.FirstOrDefault(b => b.MaBen == MaBenDi)?.TenBen ?? "";
    public string TenDiemDen => DanhSachBen.FirstOrDefault(b => b.MaBen == MaBenDen)?.TenBen ?? "";

    public bool CoLoc => !string.IsNullOrEmpty(GioDi)
                         || NhaXe.Count > 0
                         || GiaMin is not null
                         || GiaMax is not null
                         || DanhGiaMin is not null;
}

/* ============================ ĐẶT VÉ ============================ */

// Không còn họ tên / SĐT / email trong request: thông tin hành khách lấy từ
// tài khoản đang đăng nhập (server-side), client không thể tự khai.
public sealed record GiuChoRequest(int MaChuyen, int[] DanhSachMaGhe,
                                   HanhKhachGhe[]? HanhKhach = null);

/// <summary>
/// Tên/SĐT của người ngồi từng ghế. Đặt 2–4 ghế cho gia đình là chuyện bình
/// thường ở Việt Nam, nên vé không thể in tên chủ tài khoản cho mọi ghế.
/// Bỏ trống thì dùng thông tin chủ đơn.
/// </summary>
public sealed record HanhKhachGhe(int MaGhe, string? Ten, string? Sdt);

/// <summary>Body JSON khi khách áp mã giảm giá ở trang thanh toán.</summary>
public sealed record ApDungMaRequest(string? MaCode);

public sealed record KetQuaDatVe(
    bool ThanhCong, string? MaDon, string ThongBao, decimal TongTien = 0, int? MaDatCho = null);

public sealed record KetQuaThanhToanVm(
    bool ThanhCong,
    string ThongBao,
    string? MaDon,
    decimal SoTien,
    string? MaGiaoDich,
    bool DaXuLy = false);

/* ============================ TRA CỨU VÉ ============================ */

public class TraCuuVm
{
    public string TuKhoa { get; set; } = string.Empty;

    public List<DatCho> KetQua { get; set; } = new();
    public bool DaTimKiem { get; set; }
}

/* ============================ ADMIN ============================ */

public class DangNhapVm
{
    /// <summary>
    /// Một ô cho cả ba vai trò: khách hàng nhập số điện thoại, quản trị và nhân
    /// viên soát vé nhập tên đăng nhập. Số điện thoại chỉ gồm chữ số nên không
    /// bao giờ trùng với tên đăng nhập quản trị.
    /// </summary>
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại hoặc tên đăng nhập")]
    [Display(Name = "Số điện thoại hoặc tên đăng nhập")]
    public string TenDangNhap { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string MatKhau { get; set; } = string.Empty;

    public string? ThongBaoLoi { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <summary>
/// Quên mật khẩu: xác thực bằng OTP gửi tới số điện thoại (chính là tên đăng nhập),
/// rồi đặt mật khẩu mới. Không có bước này thì khách quên mật khẩu là mất vĩnh viễn
/// quyền truy cập vé của mình — trước đây hệ thống không có đường nào để lấy lại.
/// </summary>
public class QuenMatKhauVm
{
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại")]
    [RegularExpression(@"^0\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ (VD: 0901234567)")]
    [Display(Name = "Số điện thoại")]
    public string SoDienThoai { get; set; } = string.Empty;

    [StringLength(10)]
    [Display(Name = "Mã xác thực")]
    public string? Otp { get; set; }

    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu mới")]
    public string? MatKhauMoi { get; set; }

    [DataType(DataType.Password)]
    [Display(Name = "Xác nhận mật khẩu mới")]
    public string? XacNhanMatKhau { get; set; }

    /// <summary>Đã gửi mã chưa — quyết định có mở ô OTP và ô mật khẩu mới hay không.</summary>
    public bool DaGuiOtp { get; set; }

    public string? ThongBaoLoi { get; set; }
    public string? ThongBaoThanhCong { get; set; }
}

public class DangKyVm
{
    [Required(ErrorMessage = "Vui lòng nhập họ tên")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Họ tên từ 3 đến 100 ký tự")]
    [Display(Name = "Họ và tên")]
    public string HoTen { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại")]
    [RegularExpression(@"^0\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ (VD: 0901234567)")]
    [Display(Name = "Số điện thoại")]
    public string SoDienThoai { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email không hợp lệ")]
    [StringLength(150)]
    [Display(Name = "Email nhận vé")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string MatKhau { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng xác nhận mật khẩu")]
    [Compare(nameof(MatKhau), ErrorMessage = "Mật khẩu xác nhận không khớp")]
    [DataType(DataType.Password)]
    [Display(Name = "Xác nhận mật khẩu")]
    public string XacNhanMatKhau { get; set; } = string.Empty;

    /// <summary>Mã OTP khi nhận hồ sơ cũ (số điện thoại đã có nhưng chưa có mật khẩu).</summary>
    public string? Otp { get; set; }
    public bool DaGuiOtp { get; set; }

    /// <summary>
    /// Token giữ dữ liệu đăng ký phía máy chủ trong lúc chờ OTP. Nhờ nó, bước
    /// xác thực không bắt khách nhập lại mật khẩu.
    /// </summary>
    public string? TamToken { get; set; }

    public string? ThongBaoLoi { get; set; }
    public string? ThongBaoThanhCong { get; set; }
}

public class ChuyenXeFormVm
{
    public int? MaChuyen { get; set; }

    [Required(ErrorMessage = "Chọn tuyến")]
    public int MaTuyen { get; set; }

    [Required(ErrorMessage = "Chọn xe")]
    public int MaXe { get; set; }

    [Required, DataType(DataType.Date)]
    public DateTime NgayDi { get; set; } = MuiGio.Today.AddDays(1);

    [Required] public string GioKhoiHanh { get; set; } = "07:00";

    [Range(10000, 10000000, ErrorMessage = "Giá vé phải từ 10.000 đến 10.000.000")]
    public decimal GiaVeCoBan { get; set; } = 290000;

    public byte TrangThai { get; set; } = 1;

    /* Cột GhiChu là nvarchar(max) và trước đây không chặn độ dài: dán một đoạn
       rất dài là ghi chú đó tràn vào thẻ chuyến và phiếu vé. Chặn ở cả hai đầu. */
    [StringLength(200, ErrorMessage = "Ghi chú tối đa 200 ký tự")]
    public string? GhiChu { get; set; }

    /// <summary>Tạo lặp mỗi ngày từ NgayDi đến DenNgay.</summary>
    public bool LapHangNgay { get; set; }
    public DateTime? DenNgay { get; set; }

    public IReadOnlyList<TuyenXe> DanhSachTuyen { get; set; } = Array.Empty<TuyenXe>();
    public IReadOnlyList<Xe> DanhSachXe { get; set; } = Array.Empty<Xe>();
}

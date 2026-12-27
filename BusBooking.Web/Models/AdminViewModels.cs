using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BusBooking.Web.Models;

public sealed record ChuyenAdminDto(
    int MaChuyen, string TenTuyen, string BienSo, DateOnly NgayDi, TimeOnly Gio,
    decimal GiaVeCoBan, byte TrangThai, int TongGhe, int DaBan, int DangGiu,
    int MaTuyen = 0, int MaXe = 0, decimal GiaVip = 0, bool CoVip = false,
    bool CoTrungLich = false, bool KhacVung = false)
{
    public double TiLe => TongGhe == 0 ? 0 : Math.Round(DaBan * 100.0 / TongGhe, 1);
}

public sealed record DonHangDto(
    int MaDatCho, string MaCode, string KhachHang, string SoDienThoai,
    string TenTuyen, DateOnly NgayDi, TimeOnly Gio, int SoVe,
    decimal TongTien, byte TrangThai, DateTime NgayTao, string DanhSachGhe,
    bool DaHoanTien = false, bool ChoHoanTay = false, decimal SoTienHoan = 0,
    bool DaKhoiHanh = false,
    /// <summary>1 = online, 2 = tiền mặt tại xe.</summary>
    byte PhuongThuc = 1)
{
    public bool ThuTaiXe => PhuongThuc == 2;
    public bool ChuaThu => PhuongThuc == 2 && TrangThai == 4;
}

/* ==================== QUẢN TRỊ DANH MỤC ==================== */

public sealed record TuyenAdminDto(
    int MaTuyen, string MaCode, string TenTuyen, string BenDi, string BenDen,
    decimal? KhoangCachKm, int? ThoiGianPhut, decimal GiaVeCoBan,
    byte TrangThai, int SoChuyen);

public sealed class TuyenFormVm
{
    public int? MaTuyen { get; set; }

    [Required(ErrorMessage = "Nhập mã tuyến")]
    [StringLength(20, ErrorMessage = "Mã tối đa 20 ký tự")]
    public string MaCode { get; set; } = "";

    [StringLength(200)]
    public string? TenTuyen { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Chọn bến đi")]
    public int MaBenDi { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Chọn bến đến")]
    public int MaBenDen { get; set; }

    [Range(1, 5000, ErrorMessage = "Khoảng cách 1–5.000 km")]
    public decimal? KhoangCachKm { get; set; }

    [Range(1, 5000, ErrorMessage = "Thời gian 1–5.000 phút")]
    public int? ThoiGianPhut { get; set; }

    [Range(0, 100_000_000, ErrorMessage = "Giá vé không hợp lệ")]
    public decimal GiaVeCoBan { get; set; }

    public byte TrangThai { get; set; } = 1;

    public IReadOnlyList<BenXe> DanhSachBen { get; set; } = Array.Empty<BenXe>();
    public bool CoChuyenSapChay { get; set; }
}

public sealed record NhaXeAdminDto(
    int MaNhaXe, string MaCode, string TenNhaXe, string MauLogo, string? AnhUrl,
    string? TinhThanh, decimal DiemDanhGia, int SoXe, byte TrangThai);

public sealed class NhaXeFormVm
{
    public int? MaNhaXe { get; set; }

    [Required(ErrorMessage = "Nhập mã nhà xe")]
    [StringLength(20)]
    [RegularExpression(@"^[A-Za-z0-9_-]{2,20}$",
        ErrorMessage = "Mã nhà xe chỉ gồm chữ, số, gạch ngang/gạch dưới (2–20 ký tự)")]
    public string MaCode { get; set; } = "";

    [Required(ErrorMessage = "Nhập tên nhà xe")]
    [StringLength(100)]
    public string TenNhaXe { get; set; } = "";

    [StringLength(255)]
    public string? MoTa { get; set; }

    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "Màu phải dạng #RRGGBB")]
    public string MauLogo { get; set; } = "#0f2c4d";

    /* Đường dẫn ảnh do SERVER quyết định sau khi lưu tệp. Không bind từ form:
       nếu bind, người dùng sửa hidden input là gán được ảnh ngoài (overposting). */
    [BindNever]
    [StringLength(200)]
    public string? AnhUrl { get; set; }

    [Range(0, 5, ErrorMessage = "Điểm đánh giá 0–5")]
    public decimal DiemDanhGia { get; set; } = 4.5m;

    [StringLength(100)]
    public string? TinhThanh { get; set; }

    public byte TrangThai { get; set; } = 1;

    public IFormFile? AnhFile { get; set; }
    public bool CoXeDangChay { get; set; }
}

public sealed record XeAdminDto(
    int MaXe, string BienSo, string LoaiXe, byte SoTang, short SoGhe,
    byte VipMoiTang, string? NhaXe, string? TinhThanh, byte TrangThai, int SoChuyen);

public sealed class XeFormVm
{
    public int? MaXe { get; set; }

    [Required(ErrorMessage = "Nhập biển số")]
    [StringLength(15)]
    public string BienSo { get; set; } = "";

    [Required(ErrorMessage = "Nhập loại xe")]
    [StringLength(50)]
    public string LoaiXe { get; set; } = "";

    [Range(1, 2, ErrorMessage = "Số tầng 1–2")]
    public byte SoTang { get; set; } = 1;

    [Range(4, 80, ErrorMessage = "Số ghế 4–80")]
    public short SoGhe { get; set; } = 40;

    [Range(0, 80, ErrorMessage = "Số ghế VIP không hợp lệ")]
    public byte VipMoiTang { get; set; }

    public int? MaNhaXe { get; set; }
    public byte TrangThai { get; set; } = 1;

    public IReadOnlyList<NhaXe> DanhSachNhaXe { get; set; } = Array.Empty<NhaXe>();
    public IReadOnlyList<Ghe> DanhSachGhe { get; set; } = Array.Empty<Ghe>();
    public bool CoChuyen { get; set; }
}

public sealed class CauHinhVm
{
    [Range(0, 100, ErrorMessage = "Phụ thu 0–100%")]
    [Display(Name = "Phụ thu ghế VIP (%)")]
    public decimal PhuThuVip { get; set; }

    [Range(0, 240, ErrorMessage = "Thời gian quay đầu 0–240 phút")]
    [Display(Name = "Thời gian quay đầu (phút)")]
    public int ThoiGianQuayDau { get; set; } = 30;
}

/* ==================== BÁO CÁO TIỀN MẶT THU TẠI XE ==================== */

public sealed record ThuTienMatChuyenDto(int MaChuyen, string TenTuyen, DateOnly NgayDi,
                                         TimeOnly Gio, string BienSo,
                                         int SoDon, decimal TongTien);

public sealed record ThuTienMatNhanVienDto(string NguoiThu, int SoDon, decimal TongTien);

public sealed record ThuTienMatDongDto(int MaDatCho, string MaCode, string KhachHang,
                                       string SoDienThoai, string TenTuyen,
                                       DateOnly NgayDi, TimeOnly Gio,
                                       decimal SoTien, DateTime? ThoiGianThu,
                                       string? NguoiThu);

public sealed class ThuTienMatVm
{
    public DateOnly Tu { get; set; }
    public DateOnly Den { get; set; }
    public decimal TongTien { get; set; }
    public int SoDon { get; set; }

    /// <summary>Tiền mặt đã thu nhưng chưa đối chiếu xong (đơn còn chờ thu).</summary>
    public decimal ChoThu { get; set; }
    public int SoDonChoThu { get; set; }

    public IReadOnlyList<ThuTienMatChuyenDto> TheoChuyen { get; set; } = Array.Empty<ThuTienMatChuyenDto>();
    public IReadOnlyList<ThuTienMatNhanVienDto> TheoNhanVien { get; set; } = Array.Empty<ThuTienMatNhanVienDto>();
    public IReadOnlyList<ThuTienMatDongDto> ChiTiet { get; set; } = Array.Empty<ThuTienMatDongDto>();
}

/* ==================== NHÂN VIÊN SOÁT VÉ ==================== */

public sealed class NhanVienFormVm
{
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Nhập tên đăng nhập")]
    [System.ComponentModel.DataAnnotations.StringLength(50, MinimumLength = 3,
        ErrorMessage = "Tên đăng nhập 3–50 ký tự")]
    [System.ComponentModel.DataAnnotations.RegularExpression(@"^[A-Za-z0-9._-]+$",
        ErrorMessage = "Chỉ dùng chữ không dấu, số, dấu chấm/gạch")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Tên đăng nhập")]
    public string TenDangNhap { get; set; } = "";

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Nhập họ tên")]
    [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 2)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Họ tên")]
    public string HoTen { get; set; } = "";

    [System.ComponentModel.DataAnnotations.StringLength(11)]
    [System.ComponentModel.DataAnnotations.RegularExpression(@"^0\d{9,10}$",
        ErrorMessage = "Số điện thoại không hợp lệ")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Số điện thoại")]
    public string? SoDienThoai { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Nhập mật khẩu ban đầu")]
    [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 8,
        ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Mật khẩu ban đầu")]
    public string MatKhau { get; set; } = "";
}

public sealed class DatLaiMatKhauVm
{
    public int MaNhanVien { get; set; }

    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Nhập mật khẩu mới")]
    [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 8,
        ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    [System.ComponentModel.DataAnnotations.DataType(System.ComponentModel.DataAnnotations.DataType.Password)]
    public string MatKhau { get; set; } = "";
}

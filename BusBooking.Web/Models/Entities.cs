using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BusBooking.Web.Services;

namespace BusBooking.Web.Models;

[Table("BenXe", Schema = "dbo")]
public class BenXe
{
    [Key] public int MaBen { get; set; }
    public string MaCode { get; set; } = default!;
    public string TenBen { get; set; } = default!;
    public string TinhThanh { get; set; } = default!;
    public string? DiaChi { get; set; }
    public byte TrangThai { get; set; } = 1;
}

[Table("TuyenXe", Schema = "dbo")]
public class TuyenXe
{
    [Key] public int MaTuyen { get; set; }
    public string MaCode { get; set; } = default!;
    public string TenTuyen { get; set; } = default!;
    public int MaBenDi { get; set; }
    public int MaBenDen { get; set; }
    public decimal? KhoangCachKm { get; set; }
    public int? ThoiGianPhut { get; set; }
    /// <summary>Giá vé mặc định của tuyến; form tạo chuyến tự điền giá này.</summary>
    public decimal? GiaVeCoBan { get; set; }
    public byte TrangThai { get; set; } = 1;

    public BenXe BenDi { get; set; } = default!;
    public BenXe BenDen { get; set; } = default!;
    public ICollection<ChuyenXe> DsChuyen { get; set; } = new List<ChuyenXe>();
}

[Table("NhaXe", Schema = "dbo")]
public class NhaXe
{
    [Key] public int MaNhaXe { get; set; }
    public string MaCode { get; set; } = default!;
    public string TenNhaXe { get; set; } = default!;
    public string? MoTa { get; set; }
    /// <summary>Màu nền logo (monogram 2 chữ cái) - hex #RRGGBB.</summary>
    public string MauLogo { get; set; } = "#0f2c4d";
    /// <summary>Ảnh nội thất xe, dùng làm thumbnail trong kết quả tìm kiếm.</summary>
    public string? AnhUrl { get; set; }
    public decimal DiemDanhGia { get; set; }
    public int SoDanhGia { get; set; }
    /// <summary>Vùng hoạt động (tỉnh/thành) — dùng để lọc xe phù hợp với tuyến.</summary>
    public string? TinhThanh { get; set; }
    public byte TrangThai { get; set; } = 1;

    public ICollection<Xe> DsXe { get; set; } = new List<Xe>();
}

[Table("Xe", Schema = "dbo")]
public class Xe
{
    [Key] public int MaXe { get; set; }
    public string BienSo { get; set; } = default!;
    public string LoaiXe { get; set; } = default!;
    public byte SoTang { get; set; } = 1;
    public short SoGhe { get; set; }
    /// <summary>Số ghế VIP đầu mỗi tầng khi sinh sơ đồ ghế.</summary>
    public byte VipMoiTang { get; set; }
    public byte TrangThai { get; set; } = 1;

    public int? MaNhaXe { get; set; }
    public NhaXe? NhaXe { get; set; }

    public ICollection<Ghe> DsGhe { get; set; } = new List<Ghe>();
}

/// <summary>Mã giảm giá: công khai (MaKhachHang NULL), đổi điểm, hoặc mã cá nhân.</summary>
[Table("MaGiamGia", Schema = "dbo")]
public class PhieuGiamGia
{
    [Key] public int MaGiamGia { get; set; }
    public string MaCode { get; set; } = default!;
    public string Ten { get; set; } = default!;
    public string? MoTa { get; set; }

    /// <summary>1 = giảm theo %, 2 = giảm số tiền.</summary>
    public byte Loai { get; set; }
    public decimal GiaTri { get; set; }
    public decimal? GiaTriToiDa { get; set; }
    public decimal DonToiThieu { get; set; }

    public DateTime? NgayBatDau { get; set; }
    public DateTime? NgayKetThuc { get; set; }
    public int? SoLuong { get; set; }
    public int DaDung { get; set; }
    public int MoiKhach { get; set; } = 1;

    /// <summary>Số điểm cần để đổi; 0 = mã công khai/dùng trực tiếp.</summary>
    public int DiemDoi { get; set; }

    /// <summary>NULL = mã công khai; có giá trị = mã riêng của khách.</summary>
    public int? MaKhachHang { get; set; }

    public byte TrangThai { get; set; } = 1;
    public DateTime NgayTao { get; set; } = MuiGio.Now;
}

/// <summary>Sổ điểm thưởng: +10 mỗi chuyến, -điểm khi đổi mã.</summary>
[Table("DiemThuong", Schema = "dbo")]
public class DiemThuong
{
    [Key] public long MaDiem { get; set; }
    public int MaKhachHang { get; set; }
    public int? MaDatCho { get; set; }
    public int? MaGiamGia { get; set; }
    public int SoDiem { get; set; }

    /// <summary>1 = cộng chuyến, 2 = đổi mã, 3 = điều chỉnh.</summary>
    public byte Loai { get; set; }
    public string? MoTa { get; set; }
    public DateTime NgayTao { get; set; } = MuiGio.Now;

    public PhieuGiamGia? MaGiamGiaNavigation { get; set; }
}

/// <summary>Đánh giá chuyến đi (sao + bình luận) cho nhà xe.</summary>
[Table("DanhGia", Schema = "dbo")]
public class DanhGia
{
    [Key] public long MaDanhGia { get; set; }
    public int MaKhachHang { get; set; }
    public int MaNhaXe { get; set; }
    public int? MaDatCho { get; set; }
    public byte SoSao { get; set; }
    public string? BinhLuan { get; set; }
    public byte TrangThai { get; set; } = 1;
    public DateTime NgayTao { get; set; } = MuiGio.Now;

    public KhachHang KhachHang { get; set; } = default!;
    public NhaXe NhaXe { get; set; } = default!;
    public DatCho? DatCho { get; set; }
}

/// <summary>Cấu hình hệ thống dạng khóa/giá trị (phụ thu VIP, thời gian quay đầu...).</summary>
[Table("CauHinh", Schema = "dbo")]
public class CauHinh
{
    [Key] public string Khoa { get; set; } = default!;
    public string GiaTri { get; set; } = default!;
    public string? MoTa { get; set; }
}

[Table("Ghe", Schema = "dbo")]
public class Ghe
{
    [Key] public int MaGhe { get; set; }
    public int MaXe { get; set; }
    public string SoGhe { get; set; } = default!;
    public byte Tang { get; set; } = 1;
    public short ViTri { get; set; }
    public byte LoaiGhe { get; set; } = 1;
    public Xe Xe { get; set; } = default!;
}

[Table("ChuyenXe", Schema = "dbo")]
public class ChuyenXe
{
    [Key] public int MaChuyen { get; set; }
    public int MaTuyen { get; set; }
    public int MaXe { get; set; }
    public DateOnly NgayDi { get; set; }
    public TimeOnly GioKhoiHanh { get; set; }
    public DateTime? GioDenDuKien { get; set; }
    public decimal GiaVeCoBan { get; set; }
    public byte TrangThai { get; set; } = 1;
    public string? GhiChu { get; set; }
    public DateTime NgayTao { get; set; } = MuiGio.Now;

    public TuyenXe Tuyen { get; set; } = default!;
    public Xe Xe { get; set; } = default!;
    public ICollection<ChuyenXeGhe> DsGhe { get; set; } = new List<ChuyenXeGhe>();
}

[Table("ChuyenXe_Ghe", Schema = "dbo")]
public class ChuyenXeGhe
{
    [Key] public long MaChuyenGhe { get; set; }
    public int MaChuyen { get; set; }
    public int MaGhe { get; set; }
    public decimal GiaVe { get; set; }
    public byte TrangThai { get; set; }
    public int? MaDatChoGiu { get; set; }
    public DateTime? HetHanGiu { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = default!;

    public ChuyenXe Chuyen { get; set; } = default!;
    public Ghe Ghe { get; set; } = default!;
}

[Table("KhachHang", Schema = "dbo")]
public class KhachHang
{
    [Key] public int MaKhachHang { get; set; }
    public string HoTen { get; set; } = default!;
    public string SoDienThoai { get; set; } = default!;
    public string? Email { get; set; }
    /// <summary>Đường dẫn ảnh đại diện (/images/avatars/...), null = dùng monogram.</summary>
    public string? AnhDaiDien { get; set; }
    public string? MatKhauHash { get; set; }
    public DateOnly? NgaySinh { get; set; }
    public byte? GioiTinh { get; set; }
    public string? DiaChi { get; set; }
    public int DiemTichLuy { get; set; }

    /* --- Khóa đăng nhập theo tài khoản --- */
    public int SoLanSai { get; set; }
    public DateTime? KhoaDen { get; set; }

    /// <summary>
    /// Số lần đặt vé thu tại xe rồi không đến. Từ 2 lần trở lên thì tạm ẩn
    /// lựa chọn "thanh toán khi lên xe" (chỉ còn trả online).
    /// </summary>
    public int SoLanKhongDen { get; set; }

    public DateTime NgayTao { get; set; } = MuiGio.Now;
    public byte TrangThai { get; set; } = 1;
}

[Table("DatCho", Schema = "dbo")]
public class DatCho
{
    [Key] public int MaDatCho { get; set; }
    public string MaCode { get; set; } = default!;
    public int MaKhachHang { get; set; }
    public int MaChuyen { get; set; }
    public byte SoLuongVe { get; set; }
    public decimal TongTien { get; set; }
    public byte TrangThai { get; set; }
    public DateTime? HetHanThanhToan { get; set; }
    public DateTime NgayTao { get; set; } = MuiGio.Now;
    public DateTime? NgayCapNhat { get; set; }

    /* --- Hủy đơn / hoàn tiền --- */
    /// <summary>Số tiền thực hoàn khi khách hủy; null = chưa hủy.</summary>
    public decimal? SoTienHoan { get; set; }
    public DateTime? NgayHuy { get; set; }
    public string? LyDoHuy { get; set; }

    /* --- Phương thức thanh toán / thu tiền mặt tại xe --- */
    /// <summary>1 = trả online, 2 = trả tiền mặt cho nhân viên khi lên xe.</summary>
    public byte PhuongThucThanhToan { get; set; } = 1;   // PhuongThucThanhToan.Online
    public DateTime? NgayThuTien { get; set; }
    public string? NguoiThuTien { get; set; }

    /// <summary>Khách không đến (đơn thu tại xe quá giờ mà chưa thu tiền).</summary>
    public bool KhongDen { get; set; }

    /* --- Mã giảm giá --- */
    public int? MaGiamGia { get; set; }
    public decimal SoTienGiam { get; set; }
    public PhieuGiamGia? MaGiamGiaNavigation { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = default!;

    public KhachHang KhachHang { get; set; } = default!;
    public ChuyenXe Chuyen { get; set; } = default!;
    public ICollection<Ve> DsVe { get; set; } = new List<Ve>();
    public ICollection<ThanhToan> DsThanhToan { get; set; } = new List<ThanhToan>();
}

[Table("Ve", Schema = "dbo")]
public class Ve
{
    [Key] public long MaVe { get; set; }
    public Guid MaVeDienTu { get; set; }
    public int MaDatCho { get; set; }
    public int MaChuyen { get; set; }
    public int MaGhe { get; set; }
    public int MaKhachHang { get; set; }
    public string? TenHanhKhach { get; set; }
    public string? SdtHanhKhach { get; set; }
    public decimal GiaVe { get; set; }
    public byte TrangThai { get; set; }
    public DateTime NgayTao { get; set; } = MuiGio.Now;
    public DateTime? NgaySuDung { get; set; }

    [Timestamp] public byte[] RowVersion { get; set; } = default!;

    public DatCho DatCho { get; set; } = default!;
    public ChuyenXe Chuyen { get; set; } = default!;
    public Ghe Ghe { get; set; } = default!;
}

[Table("ThanhToan", Schema = "dbo")]
public class ThanhToan
{
    [Key] public long MaThanhToan { get; set; }
    public int MaDatCho { get; set; }
    public string PhuongThuc { get; set; } = default!;
    public decimal SoTien { get; set; }
    public string MaGiaoDich { get; set; } = default!;
    public string? MaGiaoDichNH { get; set; }
    public string? MaNganHang { get; set; }
    public byte TrangThai { get; set; }
    public string? MaPhanHoi { get; set; }
    public string? ThongDiep { get; set; }
    public string? DuLieuTho { get; set; }
    public DateTime ThoiGianTao { get; set; } = MuiGio.Now;
    public DateTime? ThoiGianTT { get; set; }

    /* --- Hoàn tiền qua cổng thanh toán --- */
    public decimal? SoTienHoan { get; set; }
    public string? MaGiaoDichHoan { get; set; }
    public DateTime? ThoiGianHoan { get; set; }
    public string? MaPhanHoiHoan { get; set; }

    public DatCho DatCho { get; set; } = default!;
}

/// <summary>
/// Nhật ký thao tác quản trị có ảnh hưởng tới tiền hoặc dữ liệu khách:
/// hủy đơn, hoàn tiền, hủy chuyến, đổi giá, xuất danh sách khách hàng.
/// Không có bảng này thì không trả lời được "ai đã hoàn tiền đơn này, lúc nào".
/// </summary>
[Table("AuditLog", Schema = "dbo")]
public class AuditLog
{
    [Key] public long MaAuditLog { get; set; }

    /// <summary>Tên đăng nhập / họ tên người thực hiện (lấy từ cookie đăng nhập).</summary>
    public string NguoiThucHien { get; set; } = "";

    /// <summary>Admin / KhachHang / HeThong.</summary>
    public string VaiTro { get; set; } = "";

    /// <summary>Mã hành động: HuyDon, HoanTien, HuyChuyen, DoiGia, XuatCsv...</summary>
    public string HanhDong { get; set; } = "";

    /// <summary>Đối tượng bị tác động, ví dụ "DatCho:123" hoặc "ChuyenXe:45".</summary>
    public string DoiTuong { get; set; } = "";

    /// <summary>Mô tả thêm (số tiền, lý do, số dòng xuất...).</summary>
    public string? ChiTiet { get; set; }

    public string? DiaChiIp { get; set; }

    public DateTime ThoiGian { get; set; } = MuiGio.Now;
}

/// <summary>
/// Nhân viên soát vé — tài khoản nội bộ, KHÔNG phải khách hàng.
/// Chỉ được vào khu vực soát vé / thu tiền mặt, không vào được /admin.
/// </summary>
[Table("NhanVien", Schema = "dbo")]
public class NhanVien
{
    [Key] public int MaNhanVien { get; set; }

    /// <summary>Tên đăng nhập, không dấu (ràng buộc ở CSDL).</summary>
    public string TenDangNhap { get; set; } = default!;
    public string HoTen { get; set; } = default!;
    public string? SoDienThoai { get; set; }
    public string MatKhauHash { get; set; } = default!;

    public bool TrangThai { get; set; } = true;

    public int SoLanSai { get; set; }
    public DateTime? KhoaDen { get; set; }

    public DateTime NgayTao { get; set; } = MuiGio.Now;
    public DateTime? LanDangNhapCuoi { get; set; }
}

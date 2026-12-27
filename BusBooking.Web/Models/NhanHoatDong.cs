namespace BusBooking.Web.Models;

/// <summary>
/// Nhãn đọc được cho nhật ký quản trị.
///
/// Mã hành động lưu trong DB là tên hàm C# (XuatBaoCao, ThuTienTaiXe,
/// DatLaiMatKhauNhanVien…). Hiển thị nguyên xi thì người dùng đọc thấy
/// "XuatBaoCao BaoCao" — trông như stack trace, không phải lịch sử thao tác.
/// Lớp này dịch mã sang câu tiếng Việt, cùng cách với <see cref="TrangThaiDon"/>.
/// </summary>
public static class NhanHoatDong
{
    /// <summary>Tên thao tác hiển thị cho người dùng.</summary>
    public static string Nhan(string hanhDong) => hanhDong switch
    {
        "HuyDon" => "Huỷ đơn",
        "HuyChuyen" => "Huỷ chuyến",
        "KhongDen" => "Đánh dấu khách không đến",
        "ThuTienTaiXe" => "Thu tiền tại xe",
        "XuatCsv" => "Xuất danh sách đơn",
        "XuatBaoCao" => "Xuất báo cáo tổng hợp",
        "ThemNhanVien" => "Thêm nhân viên",
        "DatLaiMatKhauNhanVien" => "Đặt lại mật khẩu nhân viên",
        "DoiTrangThaiNhanVien" => "Đổi trạng thái nhân viên",
        "ThemNhaXe" => "Thêm nhà xe",
        "SuaNhaXe" => "Sửa nhà xe",
        "SuaChuyen" => "Sửa chuyến",
        // Mã lạ (bản ghi cũ, hoặc hành động mới chưa khai báo): hiện nguyên mã
        // còn hơn giấu đi — thà xấu mà còn dấu vết để tra.
        _ => hanhDong
    };

    /// <summary>Nhóm thao tác, dùng để tô màu chấm đầu dòng.</summary>
    public static string Nhom(string hanhDong) => hanhDong switch
    {
        "HuyDon" or "HuyChuyen" or "KhongDen" => "xoa",
        "ThuTienTaiXe" => "tien",
        "XuatCsv" or "XuatBaoCao" => "xuat",
        _ => "sua"
    };

    /// <summary>
    /// Đối tượng bị tác động, dạng "Đơn #1258" / "Nhân viên soatve1".
    /// Trả về null khi chuỗi chỉ là tên bảng không kèm mã ("DatCho", "BaoCao")
    /// — đó là nhiễu, không phải thông tin; dòng nhật ký sẽ bỏ qua.
    /// </summary>
    public static string? DoiTuong(string doiTuong)
    {
        if (string.IsNullOrWhiteSpace(doiTuong)) return null;

        var i = doiTuong.IndexOf(':');
        if (i < 0) return null;

        var bang = doiTuong[..i];
        var ma = doiTuong[(i + 1)..];

        return bang switch
        {
            "DatCho" => $"Đơn #{ma}",
            "ChuyenXe" => $"Chuyến #{ma}",
            "NhanVien" => $"Nhân viên {ma}",
            "NhaXe" => $"Nhà xe #{ma}",
            "TuyenXe" => $"Tuyến #{ma}",
            _ => $"{bang} {ma}"
        };
    }
}

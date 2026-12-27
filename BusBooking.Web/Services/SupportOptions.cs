namespace BusBooking.Web.Services;

/// <summary>
/// Thông tin liên hệ hiển thị cho khách (footer, trang đăng nhập, trang tài khoản).
///
/// Vì sao phải cấu hình: trước đây hotline "1900 0000" và email
/// "hotro@busbooking.vn" được viết cứng trong view và đi thẳng lên bản chạy
/// thật — khách bấm vào là gọi vào số không tồn tại. Giờ để trống trong
/// appsettings thì khối liên hệ tự ẩn, và chủ site chỉ cần điền một chỗ.
/// </summary>
public sealed class SupportOptions
{
    /// <summary>Số hotline hiển thị, ví dụ "1900 1234". Để trống = không hiển thị.</summary>
    public string? Hotline { get; set; }

    /// <summary>Email hỗ trợ. Để trống = không hiển thị.</summary>
    public string? Email { get; set; }

    /// <summary>Giờ trực, ví dụ "7:00 – 22:00 hằng ngày".</summary>
    public string? GioMoCua { get; set; }

    public bool CoHotline => !string.IsNullOrWhiteSpace(Hotline);
    public bool CoEmail => !string.IsNullOrWhiteSpace(Email);
    public bool CoGio => !string.IsNullOrWhiteSpace(GioMoCua);

    /// <summary>Số đã bỏ khoảng trắng/dấu chấm để đưa vào href="tel:".</summary>
    public string HotlineTel
    {
        get
        {
            if (!CoHotline) return string.Empty;
            var so = new string(Hotline!.Where(char.IsDigit).ToArray());
            return so.StartsWith('0') ? so : "+84" + so.TrimStart('0');
        }
    }
}

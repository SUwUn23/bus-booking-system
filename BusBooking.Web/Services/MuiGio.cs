namespace BusBooking.Web.Services;

/// <summary>
/// Giờ Việt Nam (UTC+7), độc lập với múi giờ của máy chủ.
///
/// <para>
/// Toàn bộ nghiệp vụ so sánh mốc thời gian — "chuyến đã khởi hành chưa",
/// "còn bao lâu được hoàn tiền", "vé này có phải chuyến hôm nay" — đều phải
/// tính theo giờ Việt Nam. Máy chủ đặt ở UTC (hoặc bất kỳ múi giờ nào khác)
/// mà dùng <c>DateTime.Now</c> sẽ lệch 7 giờ: chuyến 22:30 hôm nay bị coi là
/// đã chạy từ 15:30, hoặc ngược lại, chuyến đã chạy vẫn bán được vé.
/// </para>
///
/// <para>
/// Dùng <c>DateTime.UtcNow</c> rồi quy đổi, không phụ thuộc
/// <c>TimeZoneInfo.Local</c>, nên kết quả giống nhau trên mọi máy.
/// </para>
/// </summary>
public static class MuiGio
{
    /// <summary>IANA trước, Windows ID sau (máy Windows không luôn có dữ liệu IANA).</summary>
    private static readonly TimeZoneInfo Vn = TimMuiGioVn();

    private static TimeZoneInfo TimMuiGioVn()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        // Không tìm được dữ liệu múi giờ: UTC+7 cố định, không có giờ mùa hè.
        return TimeZoneInfo.CreateCustomTimeZone("VN+7", TimeSpan.FromHours(7), "Việt Nam", "Việt Nam");
    }

    /// <summary>Thời điểm hiện tại theo giờ Việt Nam.</summary>
    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Vn);

    /// <summary>Ngày hôm nay theo giờ Việt Nam.</summary>
    public static DateTime Today => Now.Date;

    /// <summary>Ngày hôm nay dạng <see cref="DateOnly"/>.</summary>
    public static DateOnly HomNay => DateOnly.FromDateTime(Now);

    /// <summary>Giờ hiện tại dạng <see cref="TimeOnly"/>.</summary>
    public static TimeOnly BayGio => TimeOnly.FromDateTime(Now);

    /// <summary>Tên múi giờ đang dùng (ghi log lúc khởi động).</summary>
    public static string TenMuiGio => $"{Vn.Id} ({Vn.BaseUtcOffset})";
}

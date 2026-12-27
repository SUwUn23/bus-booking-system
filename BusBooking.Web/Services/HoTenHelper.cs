namespace BusBooking.Web.Services;

/// <summary>
/// Che họ tên khi hiển thị trên màn hình có thể bị người khác nhìn thấy.
/// "Nguyễn Văn An" -> "Nguyễn V*** A***" (giữ tên đệm đầu, che phần còn lại).
/// </summary>
public static class HoTenHelper
{
    public static string Che(string? hoTen)
    {
        if (string.IsNullOrWhiteSpace(hoTen)) return "";

        var phan = hoTen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (phan.Length == 1)
            return phan[0].Length <= 2
                ? phan[0][0] + "***"
                : phan[0][0] + new string('*', phan[0].Length - 1);

        return string.Join(' ', phan.Select((tu, i) => i == 0 ? tu : tu[0] + "***"));
    }
}

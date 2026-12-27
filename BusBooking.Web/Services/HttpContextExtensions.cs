namespace BusBooking.Web.Services;

public static class HttpContextExtensions
{
    /// <summary>
    /// IP của khách để gửi VNPay (vnp_IpAddr) và ghi log.
    ///
    /// Yêu cầu <c>app.UseForwardedHeaders()</c> chạy trước: khi đó
    /// <see cref="HttpContext.Connection"/> đã được sửa theo X-Forwarded-For
    /// của proxy tin cậy. Không có bước đó thì sau IIS/Nginx/Azure giá trị này
    /// là IP của proxy, không phải IP khách.
    /// </summary>
    public static string LayIp(this HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;

        if (ip is not null && ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        var s = ip?.ToString();

        return string.IsNullOrWhiteSpace(s) || s is "::1" or "0.0.0.1"
            ? "127.0.0.1"
            : s;
    }
}

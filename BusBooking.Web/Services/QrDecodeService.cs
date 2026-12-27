using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using ZXing;
using ZXing.Common;

namespace BusBooking.Web.Services;

/// <summary>
/// Đọc mã QR từ ẢNH (chụp màn hình, ảnh điện thoại, ảnh dán từ clipboard).
///
/// <para>
/// Quầy vé không có máy quét cầm tay, nên nhân viên chỉ cần dán/chọn ảnh chứa
/// mã QR của khách. Ảnh được giải mã ngay trên máy chủ bằng ZXing + ImageSharp
/// (thuần .NET, không cần thư viện native nên chạy được trên shared hosting).
/// </para>
/// </summary>
public sealed class QrDecodeService
{
    /// <summary>Ảnh lớn hơn mức này sẽ được thu nhỏ trước khi giải mã (chỉ để nhanh).</summary>
    private const int CanhToiDa = 1600;

    /// <summary>Chặn ảnh "bom giải nén": quá 60 triệu điểm ảnh thì từ chối.</summary>
    private const long DiemAnhToiDa = 60_000_000;

    /// <summary>
    /// Trả về nội dung mã QR đầu tiên đọc được, hoặc <c>null</c> nếu ảnh không có QR.
    /// </summary>
    public string? DocTuAnh(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;

        // Đọc kích thước trước khi giải mã toàn bộ: một PNG 8 MB có thể phình ra
        // hàng trăm MB trong RAM nếu kích thước điểm ảnh vô lý.
        IImageInfo? thongTin;
        try { thongTin = Image.Identify(bytes); }
        catch { return null; }

        if (thongTin is null) return null;
        if ((long)thongTin.Width * thongTin.Height > DiemAnhToiDa) return null;

        using var daNap = Image.Load<Rgba32>(bytes);

        // Ảnh GIF động: chỉ lấy khung đầu, tránh xử lý hàng trăm khung.
        using var khung = daNap.Frames.Count > 1 ? daNap.Frames.CloneFrame(0) : null;
        var goc = khung ?? daNap;

        // Ảnh chụp màn hình điện thoại thường 1080–2400px: thu nhỏ cho nhanh,
        // nhưng giữ tối thiểu 800px để QR còn đủ điểm ảnh cho ZXing.
        if (goc.Width > CanhToiDa || goc.Height > CanhToiDa)
        {
            goc.Mutate(x => x.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Max,
                Size = new Size(CanhToiDa, CanhToiDa),
                Sampler = KnownResamplers.Bicubic
            }));
        }

        // Thử lần lượt vài biến thể: ảnh gốc → xám + tăng tương phản → đảo màu.
        // Vé in trên nền trắng hay ảnh chụp màn hình tối đều có cơ hội đọc được.
        var banSao = new List<Image<Rgba32>>();

        try
        {
            try { banSao.Add(goc.Clone(x => x.Grayscale().Contrast(1.6f))); }
            catch { /* bỏ qua biến thể lỗi, vẫn còn ảnh gốc */ }

            try { banSao.Add(goc.Clone(x => x.Grayscale().Invert().Contrast(1.4f))); }
            catch { /* bỏ qua */ }

            var text = ThuDoc(goc, daoNguoc: false);
            if (!string.IsNullOrWhiteSpace(text)) return text;

            foreach (var anh in banSao)
            {
                text = ThuDoc(anh, daoNguoc: false) ?? ThuDoc(anh, daoNguoc: true);
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }

            return null;
        }
        finally
        {
            foreach (var anh in banSao) anh.Dispose();
        }
    }

    private static string? ThuDoc(Image<Rgba32> anh, bool daoNguoc)
    {
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions
            {
                TryHarder = true,
                TryInverted = daoNguoc,
                PossibleFormats = new[] { BarcodeFormat.QR_CODE }
            }
        };

        try
        {
            var kq = reader.Decode(anh);
            return kq?.Text;
        }
        catch
        {
            // ZXing có thể ném với ảnh quá nhỏ / định dạng lạ — coi như không đọc được.
            return null;
        }
    }
}

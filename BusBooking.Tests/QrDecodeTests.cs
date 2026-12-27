using BusBooking.Web.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace BusBooking.Tests;

/// <summary>
/// Bộ đọc QR từ ảnh là trái tim của trang soát vé mới (quầy không có máy quét).
/// Nếu nó hỏng thì nhân viên không soát được vé nào, nên phải có test thật:
/// sinh QR → giải mã lại → so khớp từng ký tự.
/// </summary>
public class QrDecodeTests
{
    private const string Payload =
        "https://busbooking2026.runasp.net/ve/xac-thuc/0123456789abcdef0123456789abcdef.BB000123?sig=A1B2C3D4E5F60718";

    [Fact]
    public void DocDuocQr_SinhTrucTiep()
    {
        var png = new QrCodeService().TaoPng(Payload);

        var text = new QrDecodeService().DocTuAnh(png);

        Assert.Equal(Payload, text);
    }

    [Fact]
    public void DocDuocQr_TrongAnhChupManHinh_CoNhieuNenTrang()
    {
        // Mô phỏng ảnh chụp màn hình: mã QR nhỏ nằm giữa khung 900x700 trắng.
        var png = new QrCodeService().TaoPng(Payload, pixelsPerModule: 5);

        using var ma = Image.Load<Rgba32>(png);
        using var khung = new Image<Rgba32>(900, 700, Color.White);
        khung.Mutate(x => x.DrawImage(ma, new Point(250, 180), 1f));

        using var ms = new MemoryStream();
        khung.SaveAsPng(ms);

        var text = new QrDecodeService().DocTuAnh(ms.ToArray());

        Assert.Equal(Payload, text);
    }

    [Fact]
    public void DocDuocQr_SauKhiThuNhoAnhRatLon()
    {
        // Ảnh 3000px (điện thoại chụp) phải được thu nhỏ mà vẫn đọc được.
        var png = new QrCodeService().TaoPng(Payload, pixelsPerModule: 10);

        using var ma = Image.Load<Rgba32>(png);
        using var khung = new Image<Rgba32>(3000, 3000, Color.White);
        khung.Mutate(x => x.DrawImage(ma, new Point(900, 900), 1f));

        using var ms = new MemoryStream();
        khung.SaveAsPng(ms);

        Assert.Equal(Payload, new QrDecodeService().DocTuAnh(ms.ToArray()));
    }

    [Fact]
    public void AnhKhongCoQr_TraVeNull()
    {
        using var trang = new Image<Rgba32>(400, 400, Color.White);
        using var ms = new MemoryStream();
        trang.SaveAsPng(ms);

        Assert.Null(new QrDecodeService().DocTuAnh(ms.ToArray()));
    }

    [Fact]
    public void DuLieuKhongPhaiAnh_TraVeNull()
    {
        var svc = new QrDecodeService();

        Assert.Null(svc.DocTuAnh(Array.Empty<byte>()));
        Assert.Null(svc.DocTuAnh(new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04 }));
    }
}

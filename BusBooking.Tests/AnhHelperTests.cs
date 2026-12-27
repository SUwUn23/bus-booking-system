using System.Text;
using BusBooking.Web.Services;

namespace BusBooking.Tests;

/// <summary>
/// Kiểm thử lớp kiểm tra ảnh tải lên và tiện ích đặt tên tệp.
/// Đây là lớp chặn tệp giả mạo và đường dẫn thoát khỏi thư mục ảnh.
/// </summary>
public class AnhHelperTests
{
    private static byte[] Bytes(params byte[] b) => b;

    [Fact]
    public void NhanDien_JpegHopLe()
        => Assert.Equal("jpg", AnhHelper.NhanDien(Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10)));

    [Fact]
    public void NhanDien_PngHopLe()
        => Assert.Equal("png", AnhHelper.NhanDien(
            Bytes(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00)));

    [Fact]
    public void NhanDien_WebpHopLe()
        => Assert.Equal("webp", AnhHelper.NhanDien(
            Bytes((byte)'R', (byte)'I', (byte)'F', (byte)'F',
                  0, 0, 0, 0,
                  (byte)'W', (byte)'E', (byte)'B', (byte)'P')));

    [Fact]
    public void NhanDien_HtmlDoiTenThanhPng_BiTuChoi()
    {
        // "<html><script>..." — đây chính là kiểu tấn công mà chỉ kiểm tra
        // phần mở rộng tên tệp không chặn được.
        var html = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");
        Assert.Null(AnhHelper.NhanDien(html));
    }

    [Fact]
    public void NhanDien_TepRong_BiTuChoi()
        => Assert.Null(AnhHelper.NhanDien(ReadOnlySpan<byte>.Empty));

    [Fact]
    public void Slug_LoaiBoDuongDanThoatThuMuc()
    {
        var slug = AnhHelper.Slug(@"..\..\windows\system32");

        Assert.DoesNotContain("..", slug);
        Assert.DoesNotContain("\\", slug);
        Assert.DoesNotContain("/", slug);
        Assert.DoesNotContain(":", slug);
    }

    [Fact]
    public void Slug_GiuChuSoVaGachNgang()
        => Assert.Equal("phuong-trang", AnhHelper.Slug("Phuong Trang"));

    [Fact]
    public void Slug_ChuoiRong_TraVeMacDinh()
        => Assert.Equal("anh", AnhHelper.Slug("   "));

    [Fact]
    public void Slug_ChiCoKyTuLa_TraVeMacDinh()
        => Assert.Equal("nhaxe", AnhHelper.Slug("../../", "nhaxe"));
}

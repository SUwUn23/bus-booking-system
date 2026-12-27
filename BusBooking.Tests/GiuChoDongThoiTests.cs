using BusBooking.Web.Data;
using BusBooking.Web.Models;
using BusBooking.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace BusBooking.Tests;

/// <summary>
/// Kiểm thử ĐỒNG THỜI trên SQL Server thật: nhiều tài khoản cùng giành một ghế
/// thì chỉ đúng MỘT yêu cầu được giữ, và CSDL chỉ có một vé còn sống cho ghế đó.
///
/// <para>
/// Cần biến môi trường <c>BUSBOOKING_TEST_CONN</c> trỏ tới một CSDL TEST riêng
/// (đã có lược đồ, trigger và unique index <c>UX_Ve_Chuyen_Ghe_ConSong</c>).
/// Tạo bằng <c>BusBooking/01-database/_tao_db_test.sql</c>.
/// Không có biến này thì test tự bỏ qua — để <c>dotnet test</c> vẫn chạy được
/// trên máy không có SQL Server.
/// </para>
///
/// <para>
/// Test KHÔNG dùng CSDL production: mỗi lần chạy dựng dữ liệu riêng (chuyến,
/// ghế, khách có mã "TST-") rồi xoá sạch trong <c>finally</c>.
/// </para>
/// </summary>
public class GiuChoDongThoiTests
{
    private const string EnvConn = "BUSBOOKING_TEST_CONN";

    private readonly ITestOutputHelper _out;

    public GiuChoDongThoiTests(ITestOutputHelper output) => _out = output;

    private static DbContextOptions<AppDbContext> TaoOptions(string conn)
        => new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(conn, sql => sql.EnableRetryOnFailure(3))
            .Options;

    [Fact]
    public async Task NhieuTaiKhoanCungGianhMotGhe_ChiMotNguoiThang()
    {
        var conn = Environment.GetEnvironmentVariable(EnvConn);

        if (string.IsNullOrWhiteSpace(conn))
        {
            _out.WriteLine(
                $"BỎ QUA: chưa đặt {EnvConn}. " +
                "Đặt biến này trỏ tới CSDL test để chạy kiểm thử đồng thời thật.");
            return;
        }

        var opts = TaoOptions(conn);

        int maChuyen = 0, maGhe = 0, maXe = 0, maTuyen = 0, maNhaXe = 0;
        int maBen1 = 0, maBen2 = 0, khA = 0, khB = 0;

        try
        {
            // Dọn dữ liệu của lần chạy trước (nếu có) để test chạy lại được.
            await DonDepTheoMaAsync(opts);

            (maChuyen, maGhe, maXe, maTuyen, maNhaXe, maBen1, maBen2, khA, khB) =
                await DungDuLieuAsync(opts);

            /* 8 yêu cầu cùng nhắm một ghế, xuất phát gần như đồng thời.
               Mỗi yêu cầu có DbContext riêng — DbContext không thread-safe. */
            const int soLuong = 8;
            var xuatPhat = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var cacViec = Enumerable.Range(0, soLuong).Select(async i =>
            {
                await using var db = new AppDbContext(opts);
                var dichVu = new BookingService(db, NullLogger<BookingService>.Instance);

                var khach = i % 2 == 0 ? khA : khB;

                await xuatPhat.Task;   // chờ hiệu lệnh để cùng lao vào

                return await dichVu.DatVeAsync(
                    khach, new GiuChoRequest(maChuyen, new[] { maGhe }));
            }).ToArray();

            xuatPhat.SetResult();
            var ketQua = await Task.WhenAll(cacViec);

            var thang = ketQua.Where(k => k.ThanhCong).ToList();

            Assert.True(thang.Count == 1,
                $"Phải có đúng 1 yêu cầu giữ được ghế, thực tế {thang.Count}. " +
                string.Join(" | ", ketQua.Select(k => k.ThongBao)));

            /* Kiểm tra TRỰC TIẾP trong CSDL, không tin thông báo trên giao diện. */
            await using var kiemTra = new AppDbContext(opts);

            var veConSong = await kiemTra.Ves.AsNoTracking()
                .CountAsync(v => v.MaChuyen == maChuyen && v.MaGhe == maGhe && v.TrangThai != 3);

            Assert.Equal(1, veConSong);

            var ghe = await kiemTra.ChuyenXeGhes.AsNoTracking()
                .FirstAsync(g => g.MaChuyen == maChuyen && g.MaGhe == maGhe);

            Assert.Equal(1, ghe.TrangThai);              // đang giữ
            Assert.NotNull(ghe.MaDatChoGiu);
            Assert.Equal(thang[0].MaDatCho, ghe.MaDatChoGiu);   // đúng đơn thắng

            var donConLai = await kiemTra.DatChos.AsNoTracking()
                .CountAsync(d => d.MaChuyen == maChuyen);

            Assert.Equal(1, donConLai);                   // 7 yêu cầu thua không tạo đơn

            _out.WriteLine($"OK: 1/{soLuong} yêu cầu thắng, đơn {thang[0].MaDon}.");
        }
        finally
        {
            await DonDepAsync(opts, maChuyen, maXe, maTuyen, maNhaXe, maBen1, maBen2, khA, khB);
        }
    }

    /// <summary>
    /// Xoá mọi dữ liệu mang mã "TST-" — dùng ở ĐẦU mỗi lần chạy để lần chạy
    /// trước bị chết giữa chừng không để lại rác gây lỗi trùng khoá.
    /// </summary>
    private static async Task DonDepTheoMaAsync(DbContextOptions<AppDbContext> opts)
    {
        await using var db = new AppDbContext(opts);

        const string chuyenCuaTest =
            "SELECT c.MaChuyen FROM dbo.ChuyenXe c " +
            "JOIN dbo.TuyenXe t ON t.MaTuyen = c.MaTuyen WHERE t.MaCode = 'TST-T1'";

        // Nối chuỗi (không dùng interpolation) để không kích hoạt cảnh báo EF1002.
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.ThanhToan WHERE MaDatCho IN (SELECT MaDatCho FROM dbo.DatCho WHERE MaChuyen IN (" + chuyenCuaTest + "))");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.DiemThuong WHERE MaDatCho IN (SELECT MaDatCho FROM dbo.DatCho WHERE MaChuyen IN (" + chuyenCuaTest + "))");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.Ve WHERE MaChuyen IN (" + chuyenCuaTest + ")");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.DatCho WHERE MaChuyen IN (" + chuyenCuaTest + ")");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.ChuyenXe_Ghe WHERE MaChuyen IN (" + chuyenCuaTest + ")");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.ChuyenXe WHERE MaChuyen IN (" + chuyenCuaTest + ")");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.Ghe WHERE MaXe IN (SELECT MaXe FROM dbo.Xe WHERE BienSo = 'TST-00001')");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.Xe WHERE BienSo = 'TST-00001'");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.TuyenXe WHERE MaCode = 'TST-T1'");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.NhaXe WHERE MaCode = 'TST-N1'");
        await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.BenXe WHERE MaCode IN ('TST-B1', 'TST-B2')");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM dbo.KhachHang WHERE SoDienThoai IN ('0999000001', '0999000002')");
    }

    /// <summary>
    /// Dựng bến/tuyến/nhà xe/xe/ghế/chuyến/khách với mã "TST-" để không đụng
    /// dữ liệu thật. Trigger TR_ChuyenXe_SinhGhe tự sinh ChuyenXe_Ghe.
    /// </summary>
    private static async Task<(int maChuyen, int maGhe, int maXe, int maTuyen,
                               int maNhaXe, int maBen1, int maBen2, int khA, int khB)>
        DungDuLieuAsync(DbContextOptions<AppDbContext> opts)
    {
        await using var db = new AppDbContext(opts);

        var ben1 = new BenXe { MaCode = "TST-B1", TenBen = "Bến Test Đi", TinhThanh = "TP.HCM" };
        var ben2 = new BenXe { MaCode = "TST-B2", TenBen = "Bến Test Đến", TinhThanh = "Đà Nẵng" };
        db.BenXes.AddRange(ben1, ben2);
        await db.SaveChangesAsync();

        var tuyen = new TuyenXe
        {
            MaCode = "TST-T1",
            TenTuyen = "Test Đi - Test Đến",
            MaBenDi = ben1.MaBen,
            MaBenDen = ben2.MaBen,
            ThoiGianPhut = 120,
            GiaVeCoBan = 200_000m
        };

        var nha = new NhaXe { MaCode = "TST-N1", TenNhaXe = "Nhà xe Test" };
        db.TuyenXes.Add(tuyen);
        db.NhaXes.Add(nha);
        await db.SaveChangesAsync();

        var xe = new Xe
        {
            BienSo = "TST-00001",
            LoaiXe = "Giường nằm",
            SoGhe = 4,          // CK_Xe_SoGhe yêu cầu 4..80
            MaNhaXe = nha.MaNhaXe
        };
        db.Xes.Add(xe);
        await db.SaveChangesAsync();

        var dsGhe = new List<Ghe>();
        for (var i = 1; i <= 4; i++)
            dsGhe.Add(new Ghe { MaXe = xe.MaXe, SoGhe = $"A{i:00}", Tang = 1, ViTri = (short)i });

        db.Ghes.AddRange(dsGhe);
        await db.SaveChangesAsync();

        var ghe = dsGhe[0];     // A01 — ghế mà 8 yêu cầu cùng giành

        var chuyen = new ChuyenXe
        {
            MaTuyen = tuyen.MaTuyen,
            MaXe = xe.MaXe,
            NgayDi = DateOnly.FromDateTime(MuiGio.Now).AddDays(5),
            GioKhoiHanh = new TimeOnly(8, 0),
            GiaVeCoBan = 200_000m,
            TrangThai = 1
        };
        db.ChuyenXes.Add(chuyen);
        await db.SaveChangesAsync();     // trigger sinh ChuyenXe_Ghe

        const string sdtA = "0999000001";
        const string sdtB = "0999000002";

        /* Dọn tàn dư của lần chạy trước (nếu lần trước chết giữa chừng) để
           không vướng UQ_KhachHang_SoDienThoai. */
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.KhachHang WHERE SoDienThoai IN ({sdtA}, {sdtB})");

        var a = new KhachHang { HoTen = "Khách Test A", SoDienThoai = sdtA, TrangThai = 1 };
        var b = new KhachHang { HoTen = "Khách Test B", SoDienThoai = sdtB, TrangThai = 1 };
        db.KhachHangs.AddRange(a, b);
        await db.SaveChangesAsync();

        return (chuyen.MaChuyen, ghe.MaGhe, xe.MaXe, tuyen.MaTuyen, nha.MaNhaXe,
                ben1.MaBen, ben2.MaBen, a.MaKhachHang, b.MaKhachHang);
    }

    private static async Task DonDepAsync(DbContextOptions<AppDbContext> opts,
        int maChuyen, int maXe, int maTuyen, int maNhaXe,
        int maBen1, int maBen2, int khA, int khB)
    {
        await using var db = new AppDbContext(opts);

        // Xoá theo thứ tự khoá ngoại. Vé trước để trigger nhả ghế.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.ThanhToan WHERE MaDatCho IN (SELECT MaDatCho FROM dbo.DatCho WHERE MaChuyen = {maChuyen})");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.DiemThuong WHERE MaDatCho IN (SELECT MaDatCho FROM dbo.DatCho WHERE MaChuyen = {maChuyen})");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.Ve WHERE MaChuyen = {maChuyen}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.DatCho WHERE MaChuyen = {maChuyen}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.ChuyenXe_Ghe WHERE MaChuyen = {maChuyen}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.ChuyenXe WHERE MaChuyen = {maChuyen}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.Ghe WHERE MaXe = {maXe}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.Xe WHERE MaXe = {maXe}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.TuyenXe WHERE MaTuyen = {maTuyen}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.NhaXe WHERE MaNhaXe = {maNhaXe}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.BenXe WHERE MaBen IN ({maBen1}, {maBen2})");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM dbo.KhachHang WHERE MaKhachHang IN ({khA}, {khB})");
    }
}

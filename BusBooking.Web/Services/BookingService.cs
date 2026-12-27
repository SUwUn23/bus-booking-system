using System.Data;
using System.Security.Cryptography;
using BusBooking.Web.Data;
using BusBooking.Web.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Services;

/* =============================================================================
   ĐẶT VÉ - xử lý tranh chấp bằng ATOMIC CONDITIONAL UPDATE

       UPDATE ChuyenXe_Ghe
       SET    TrangThai = 1, HetHanGiu = @hetHan
       WHERE  MaChuyen = @chuyen AND MaGhe = @ghe AND TrangThai = 0

   Câu UPDATE tự nó nguyên tử: SQL Server cấp khóa X lên đúng dòng được match.
   Hai request song song -> một thắng, một thấy điều kiện WHERE không còn thỏa
   -> 0 dòng bị ảnh hưởng -> biết ngay là thất bại, không cần đọc lại.
   ============================================================================= */

public interface IBookingService
{
    /// <param name="maKhachHang">Lấy từ tài khoản đang đăng nhập, KHÔNG lấy từ client.</param>
    Task<KetQuaDatVe> DatVeAsync(int maKhachHang, GiuChoRequest req, CancellationToken ct = default);

    /// <summary>
    /// Khách đã giữ ghế xong và chọn "thanh toán khi lên xe": chốt đơn sang
    /// <see cref="TrangThaiDon.ChoThuTaiXe"/>, bỏ hạn giữ chỗ và đánh dấu vé hợp lệ.
    /// Ghế chuyển sang "đã bán" nhưng đơn CHƯA tính vào doanh thu.
    /// </summary>
    Task<KetQuaHuyDon> ChonThuTaiXeAsync(int maDatCho, int maKhachHang,
                                         CancellationToken ct = default);

    /// <summary>
    /// Nhân viên xác nhận đã thu tiền mặt. Cập nhật CÓ ĐIỀU KIỆN
    /// (<c>TrangThai = 4</c> → <c>1</c>) nên bấm hai lần chỉ ghi một lần,
    /// và đơn vừa bị hủy sẽ không bị "hồi sinh".
    /// </summary>
    Task<KetQuaThuTien> ThuTienTaiXeAsync(int maDatCho, string nguoiThu,
                                          CancellationToken ct = default);

    /// <summary>
    /// Hủy đơn của chính khách đang đăng nhập. Đơn đã thanh toán sẽ được
    /// tính hoàn tiền theo <see cref="ChinhSachHoanTien"/> và ghi nhận
    /// giao dịch hoàn tiền; đơn chưa thanh toán chỉ nhả ghế.
    /// </summary>
    Task<KetQuaHuyDon> HuyDonAsync(int maDatCho, int maKhachHang, string? lyDo,
                                   CancellationToken ct = default);

    /// <summary>
    /// Hủy đơn KHÔNG kiểm tra chủ sở hữu — dành cho quản trị (hủy đơn lẻ hoặc
    /// hủy cả chuyến). <paramref name="hoanToanPhan"/> = true: nhà xe hủy nên
    /// hoàn 100% bất kể thời điểm, không áp bảng phí của khách.
    /// </summary>
    Task<KetQuaHuyDon> HuyDonAdminAsync(int maDatCho, string? lyDo,
                                        bool hoanToanPhan = true,
                                        CancellationToken ct = default);

    /// <summary>Tính trước số tiền sẽ được hoàn, dùng cho trang xác nhận hủy.</summary>
    Task<ChiTietHuyDon?> XemTruocHuyAsync(int maDatCho, int maKhachHang,
                                          CancellationToken ct = default);
}

/// <summary>Kết quả thu tiền mặt tại xe.</summary>
public sealed record KetQuaThuTien(bool Ok, string ThongDiep, decimal SoTien = 0,
                                   string? MaDon = null);

/// <summary>Kết quả một lần hủy đơn.</summary>
public sealed record KetQuaHuyDon(
    bool Ok, string ThongDiep, decimal SoTienHoan = 0, int PhanTram = 0,
    string? MaDon = null,
    /// <summary>Đơn đã thu tiền và có tiền phải hoàn -> controller gọi cổng thanh toán.</summary>
    bool CanHoanTien = false);

/// <summary>Dữ liệu cho trang xác nhận hủy: đơn + số tiền hoàn dự kiến.</summary>
public sealed record ChiTietHuyDon(DatCho Don, KetQuaHoanTien HoanTien);

public sealed class BookingService : IBookingService
{
    private const int SoPhutGiuCho = 10;
    private const int SoGheToiDa = 10;

    /// <summary>Số đơn chưa thanh toán tối đa một khách được giữ cùng lúc.</summary>
    private const int SoDonChoToiDa = 3;

    /* ---------- Giới hạn riêng cho "thanh toán khi lên xe" ----------
       Đơn thu tại xe giữ ghế VĨNH VIỄN (không tự hết hạn sau 10 phút), nên
       phải chặn lạm dụng: đặt hết chuyến rồi không đến là ghế chết. */
    private const int SoGheTaiXeToiDa = 4;
    private const int SoDonTaiXeToiDa = 2;

    /// <summary>Chuyến phải còn cách giờ khởi hành ít nhất chừng này mới cho trả tại xe.</summary>
    private const int PhutToiThieuTruocKhoiHanh = 60;

    /// <summary>Quá giờ khởi hành chừng này mà chưa thu tiền thì coi là không đến.</summary>
    private const int PhutAnHanKhongDen = 60;

    private readonly AppDbContext _db;
    private readonly ILogger<BookingService> _log;

    public BookingService(AppDbContext db, ILogger<BookingService> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<KetQuaDatVe> DatVeAsync(int maKhachHang, GiuChoRequest req,
                                              CancellationToken ct = default)
    {
        // ---------- 0. Validate ----------
        if (req.DanhSachMaGhe is null || req.DanhSachMaGhe.Length == 0)
            return new(false, null, "Vui lòng chọn ít nhất một ghế.");

        if (req.DanhSachMaGhe.Length > SoGheToiDa)
            return new(false, null, $"Mỗi đơn tối đa {SoGheToiDa} ghế.");

        if (req.DanhSachMaGhe.Distinct().Count() != req.DanhSachMaGhe.Length)
            return new(false, null, "Danh sách ghế bị trùng.");

        // Khách hàng phải tồn tại (đến từ cookie đăng nhập, không phải từ body request)
        var khach = await _db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang && x.TrangThai == 1, ct);

        if (khach is null)
            return new(false, null, "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.");

        // Sắp xếp MaGhe: mọi transaction khóa theo cùng thứ tự -> chống deadlock vòng tròn
        var maGhe = req.DanhSachMaGhe.OrderBy(x => x).ToArray();
        var now = MuiGio.Now;
        var hetHan = now.AddMinutes(SoPhutGiuCho);

        /* ---------- 0.2 Chặn giữ chỗ tràn lan ----------
           Mỗi đơn chưa thanh toán khóa ghế của người khác trong 10 phút. Không giới
           hạn thì một tài khoản có thể giữ sạch ghế của cả chuyến. */
        var soDonCho = await _db.DatChos.AsNoTracking()
            .CountAsync(x => x.MaKhachHang == maKhachHang
                             && x.TrangThai == 0
                             && x.HetHanThanhToan > now, ct);

        if (soDonCho >= SoDonChoToiDa)
            return new(false, null,
                $"Bạn đang có {soDonCho} đơn chưa thanh toán. " +
                "Vui lòng thanh toán hoặc hủy bớt trước khi đặt thêm.");

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();      // bắt buộc khi bị retry

            await using var tx = await _db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted, ct);

            try
            {
                /* ---------- 0.3 Chuyến phải còn bán được ----------
                   Kiểm tra TRONG transaction: chuyến có thể bị quản trị hủy hoặc đã
                   khởi hành đúng lúc khách bấm đặt. */
                var chuyen = await _db.ChuyenXes.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.MaChuyen == req.MaChuyen, ct);

                if (chuyen is null)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDatVe(false, null, "Chuyến xe không tồn tại.");
                }

                if (chuyen.TrangThai != 1)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDatVe(false, null,
                        "Chuyến xe đã bị hủy hoặc ngừng bán. Vui lòng chọn chuyến khác.");
                }

                if (chuyen.NgayDi.ToDateTime(chuyen.GioKhoiHanh) <= now)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaDatVe(false, null,
                        "Chuyến xe đã khởi hành. Vui lòng chọn chuyến khác.");
                }

                /* Danh sách ghế truyền vào SQL dưới dạng JSON + OPENJSON, không
                   nối chuỗi — vừa tránh SQL injection vừa không sinh cảnh báo EF1002. */
                var dsGheJson = System.Text.Json.JsonSerializer.Serialize(maGhe);

                /* ---------- 0.5 GIẢI PHÓNG VÉ HẾT HẠN TRÊN GHẾ SẮP GIÀNH ----------
                   Ghế có thể đã quá hạn giữ nhưng job dọn dẹp chưa kịp chạy, nên vé
                   "chờ thanh toán" cũ vẫn còn sống. Không hủy nó trước thì trigger
                   chống trùng + unique index sẽ chặn vé mới (dù ghế đã sẵn sàng).
                   Trigger TR_Ve_DongBoTrangThaiGhe sẽ tự nhả ghế về trống. */
                await _db.Database.ExecuteSqlRawAsync("""
                    UPDATE v
                    SET    v.TrangThai = 3
                    FROM   dbo.Ve AS v
                    JOIN   dbo.ChuyenXe_Ghe AS g
                           ON g.MaChuyen = v.MaChuyen AND g.MaGhe = v.MaGhe
                    WHERE  v.MaChuyen = {0}
                      AND  v.MaGhe IN (SELECT CAST(value AS int) FROM OPENJSON({1}))
                      AND  v.TrangThai = 0
                      AND  g.TrangThai = 1
                      AND  g.HetHanGiu < {2}
                    """, req.MaChuyen, dsGheJson, now);

                /* ---------- 1. GIÀNH GHẾ ---------- */
                var giuDuoc = 0;
                foreach (var g in maGhe)
                {
                    giuDuoc += await _db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.ChuyenXe_Ghe
                        SET    TrangThai = 1,
                               HetHanGiu = {hetHan}
                        WHERE  MaChuyen  = {req.MaChuyen}
                          AND  MaGhe     = {g}
                          AND  (TrangThai = 0
                                OR (TrangThai = 1 AND HetHanGiu < {now}))
                        """, ct);
                }

                if (giuDuoc != maGhe.Length)
                {
                    await tx.RollbackAsync(ct);
                    _log.LogInformation("Tranh chấp ghế chuyến {MaChuyen}: cần {Can}, giữ được {Duoc}",
                        req.MaChuyen, maGhe.Length, giuDuoc);
                    return new KetQuaDatVe(false, null,
                        "Rất tiếc, một hoặc nhiều ghế bạn chọn vừa được người khác đặt. Vui lòng chọn ghế khác.");
                }

                /* ---------- 2. Đọc giá trong transaction ---------- */
                var bangGia = await _db.ChuyenXeGhes.AsNoTracking()
                    .Where(x => x.MaChuyen == req.MaChuyen && maGhe.Contains(x.MaGhe))
                    .ToDictionaryAsync(x => x.MaGhe, x => x.GiaVe, ct);

                var tongTien = maGhe.Sum(g => bangGia[g]);

                /* ---------- 3. Tạo đơn + vé + thanh toán ---------- */
                var datCho = new DatCho
                {
                    MaCode = TaoMaDon(now),
                    MaKhachHang = khach.MaKhachHang,
                    MaChuyen = req.MaChuyen,
                    SoLuongVe = (byte)maGhe.Length,
                    TongTien = tongTien,
                    PhuongThucThanhToan = PhuongThucThanhToan.Online,
                    TrangThai = TrangThaiDon.ChoThanhToan,
                    HetHanThanhToan = hetHan,
                    NgayTao = now
                };
                _db.DatChos.Add(datCho);
                await _db.SaveChangesAsync(ct);

                /* Gắn đơn vào ghế đang giữ. KHÔNG dùng "AND MaDatChoGiu IS NULL":
                   ghế vừa được giành từ một lượt giữ đã hết hạn vẫn còn mã đơn cũ,
                   điều kiện NULL sẽ khiến đơn mới không được gắn -> job dọn dẹp
                   nhìn sai chủ. Trong transaction này mọi ghế đều đã thuộc đơn mới
                   (bước 1 đã kiểm tra nguyên tử), nên ghi đè là an toàn. */
                await _db.Database.ExecuteSqlRawAsync("""
                    UPDATE dbo.ChuyenXe_Ghe
                    SET    MaDatChoGiu = {0}
                    WHERE  MaChuyen = {1}
                      AND  MaGhe IN (SELECT CAST(value AS int) FROM OPENJSON({2}))
                    """, datCho.MaDatCho, req.MaChuyen, dsGheJson);

                /* Tên/SĐT theo từng ghế nếu khách đã nhập ở sơ đồ ghế. Chỉ nhận
                   ghế thuộc đơn này; ghế không khai thì in thông tin chủ đơn. */
                var hanhKhachTheoGhe = (req.HanhKhach ?? Array.Empty<HanhKhachGhe>())
                    .Where(h => h is not null && maGhe.Contains(h.MaGhe))
                    .GroupBy(h => h.MaGhe)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (var g in maGhe)
                {
                    hanhKhachTheoGhe.TryGetValue(g, out var hk);

                    var tenHk = Cat(hk?.Ten, 100);
                    var sdtHk = Cat(hk?.Sdt, 20);

                    _db.Ves.Add(new Ve
                    {
                        MaVeDienTu = Guid.NewGuid(),   // mã công khai in lên QR
                        MaDatCho = datCho.MaDatCho,
                        MaChuyen = req.MaChuyen,
                        MaGhe = g,
                        MaKhachHang = khach.MaKhachHang,
                        TenHanhKhach = string.IsNullOrWhiteSpace(tenHk) ? khach.HoTen : tenHk,
                        SdtHanhKhach = string.IsNullOrWhiteSpace(sdtHk) ? khach.SoDienThoai : sdtHk,
                        GiaVe = bangGia[g],
                        TrangThai = 0,
                        NgayTao = now
                    });
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new KetQuaDatVe(true, datCho.MaCode,
                    $"Giữ chỗ thành công. Vui lòng thanh toán trong {SoPhutGiuCho} phút.",
                    tongTien, datCho.MaDatCho);
            }
            catch (DbUpdateException ex) when (LaLoiTrungKhoa(ex))
            {
                await tx.RollbackAsync(ct);
                _log.LogWarning(ex, "Trùng khóa duy nhất khi đặt vé chuyến {MaChuyen}", req.MaChuyen);
                return new KetQuaDatVe(false, null,
                    "Ghế vừa được đặt bởi giao dịch khác. Vui lòng chọn lại.");
            }
            catch (SqlException ex) when (ex.Number == 50001)
            {
                await tx.RollbackAsync(ct);
                return new KetQuaDatVe(false, null, "Ghế đã có người đặt. Vui lòng chọn ghế khác.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                _log.LogError(ex, "Lỗi đặt vé chuyến {MaChuyen}", req.MaChuyen);
                throw;
            }
        });
    }

    /* =====================================================================
       THANH TOÁN KHI LÊN XE
       ===================================================================== */

    public async Task<KetQuaHuyDon> ChonThuTaiXeAsync(int maDatCho, int maKhachHang,
                                                      CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang, ct);

        if (don is null)
            return new KetQuaHuyDon(false, "Không tìm thấy đơn hàng của bạn.");

        if (don.TrangThai != TrangThaiDon.ChoThanhToan)
            return new KetQuaHuyDon(false, "Đơn hàng này đã được xử lý.", MaDon: don.MaCode);

        var now = MuiGio.Now;

        /* Hết hạn giữ chỗ thì KHÔNG được chuyển sang trả tại xe.
           Không thể chỉ dựa vào TrangThai: job dọn ghế chỉ chạy mỗi 30 giây nên
           có khoảng trống mà đồng hồ đã về 00:00 nhưng đơn vẫn "Chờ thanh toán".
           Đúng lúc đó mà cho chuyển sang trả tại xe là chiếm lại ghế đã bị nhả. */
        if (don.HetHanThanhToan is null || don.HetHanThanhToan <= now)
            return new KetQuaHuyDon(false,
                "Thời gian giữ chỗ đã hết. Vui lòng tìm chuyến và đặt lại.",
                MaDon: don.MaCode);

        /* Ghế phải còn đang được giữ CHO CHÍNH ĐƠN NÀY. Nếu ghế đã bị nhả rồi
           người khác giữ hoặc mua, chuyển sang trả tại xe sẽ chiếm ghế của họ.
           Kiểm tra này được lặp lại BÊN TRONG transaction (xem bên dưới) — đây
           chỉ là chốt sớm để trả thông báo rõ ràng mà không mở transaction. */

        if (don.SoLuongVe > SoGheTaiXeToiDa)
            return new KetQuaHuyDon(false,
                $"Đơn trả tiền tại xe chỉ nhận tối đa {SoGheTaiXeToiDa} ghế. " +
                "Vui lòng thanh toán trực tuyến cho đơn này.", MaDon: don.MaCode);

        var khoiHanh = don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh);

        if (khoiHanh.AddMinutes(-PhutToiThieuTruocKhoiHanh) < now)
            return new KetQuaHuyDon(false,
                $"Chuyến chỉ còn dưới {PhutToiThieuTruocKhoiHanh} phút là khởi hành, " +
                "không kịp sắp xếp trả tiền tại xe. Vui lòng thanh toán trực tuyến.",
                MaDon: don.MaCode);

        var khach = await _db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaKhachHang == maKhachHang, ct);

        if (khach is not null && khach.SoLanKhongDen >= 2)
            return new KetQuaHuyDon(false,
                "Tài khoản đã có 2 lần đặt vé rồi không đến nên tạm không dùng được " +
                "hình thức trả tiền tại xe.", MaDon: don.MaCode);

        var soDonTaiXe = await _db.DatChos.AsNoTracking()
            .CountAsync(x => x.MaKhachHang == maKhachHang
                             && x.PhuongThucThanhToan == PhuongThucThanhToan.TaiXe
                             && x.TrangThai == TrangThaiDon.ChoThuTaiXe, ct);

        if (soDonTaiXe >= SoDonTaiXeToiDa)
            return new KetQuaHuyDon(false,
                $"Bạn đang có {soDonTaiXe} đơn trả tiền tại xe chưa đi. " +
                $"Chỉ được giữ tối đa {SoDonTaiXeToiDa} đơn cùng lúc.", MaDon: don.MaCode);

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                /* Kiểm tra quyền giữ ghế BÊN TRONG transaction: nếu chỉ kiểm tra
                   trước khi mở transaction thì giữa hai thời điểm đó ghế có thể
                   bị job dọn nhả hoặc bị người khác đặt, và đơn vẫn được chốt
                   sang "thu tại xe" dù không còn ghế -> oversell. */
                var soVeConHieuLuc = await _db.Ves
                    .CountAsync(v => v.MaDatCho == maDatCho && v.TrangThai == 0, ct);

                var soGheConGiu = await _db.ChuyenXeGhes
                    .CountAsync(g => g.MaChuyen == don.MaChuyen
                                     && g.MaDatChoGiu == maDatCho
                                     && g.TrangThai == 1
                                     && g.HetHanGiu > now, ct);

                if (soVeConHieuLuc == 0 || soGheConGiu != soVeConHieuLuc)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaHuyDon(false,
                        "Ghế của đơn không còn được giữ (có thể đã hết hạn hoặc người khác đã đặt). " +
                        "Vui lòng tìm chuyến và đặt lại.", MaDon: don.MaCode);
                }

                /* Cập nhật CÓ ĐIỀU KIỆN, kèm điều kiện còn hạn: hai tab bấm cùng
                   lúc chỉ một bên thắng, và đơn vừa quá hạn (job dọn ghế chưa kịp
                   chạy) cũng không chen qua được. */
                var affected = await _db.DatChos
                    .Where(x => x.MaDatCho == maDatCho
                                && x.TrangThai == TrangThaiDon.ChoThanhToan
                                && x.HetHanThanhToan > now)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.TrangThai, TrangThaiDon.ChoThuTaiXe)
                        .SetProperty(x => x.PhuongThucThanhToan, PhuongThucThanhToan.TaiXe)
                        .SetProperty(x => x.HetHanThanhToan, (DateTime?)null)
                        .SetProperty(x => x.NgayCapNhat, now), ct);

                if (affected == 0)
                {
                    await tx.RollbackAsync(ct);

                    // Phân biệt "vừa hết hạn" với "vừa bị thay đổi" để báo đúng lý do
                    var hienTai = await _db.DatChos.AsNoTracking()
                        .Where(x => x.MaDatCho == maDatCho)
                        .Select(x => new { x.HetHanThanhToan })
                        .FirstOrDefaultAsync(ct);

                    if (hienTai is null || hienTai.HetHanThanhToan is null
                        || hienTai.HetHanThanhToan <= now)
                        return new KetQuaHuyDon(false,
                            "Thời gian giữ chỗ đã hết. Vui lòng tìm chuyến và đặt lại.",
                            MaDon: don.MaCode);

                    return new KetQuaHuyDon(false, "Đơn hàng vừa được thay đổi. Vui lòng tải lại trang.",
                        MaDon: don.MaCode);
                }

                /* Vé chuyển sang "hợp lệ" -> trigger đưa ghế sang "đã bán" và
                   giữ ghế vĩnh viễn (không còn hạn giữ chỗ). */
                await _db.Ves
                    .Where(v => v.MaDatCho == maDatCho && v.TrangThai == 0)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.TrangThai, (byte)1), ct);

                await _db.Database.ExecuteSqlRawAsync("""
                    UPDATE g
                    SET    g.HetHanGiu = NULL
                    FROM   dbo.ChuyenXe_Ghe AS g
                    JOIN   dbo.Ve AS v ON v.MaChuyen = g.MaChuyen AND v.MaGhe = g.MaGhe
                    WHERE  v.MaDatCho = {0};
                    """, new object[] { maDatCho });

                await tx.CommitAsync(ct);

                _log.LogInformation("Đơn {MaDon} chuyển sang thu tiền tại xe ({SoTien:N0}đ)",
                    don.MaCode, don.TongTien);

                return new KetQuaHuyDon(true,
                    $"Đã xác nhận. Vui lòng trả {don.TongTien:N0}đ cho nhân viên khi lên xe.",
                    MaDon: don.MaCode);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    public async Task<KetQuaThuTien> ThuTienTaiXeAsync(int maDatCho, string nguoiThu,
                                                       CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho, ct);

        if (don is null) return new KetQuaThuTien(false, "Không tìm thấy đơn hàng.");

        if (don.PhuongThucThanhToan != PhuongThucThanhToan.TaiXe)
            return new KetQuaThuTien(false, "Đơn này thanh toán trực tuyến, không thu tiền mặt.",
                don.TongTien, don.MaCode);

        var now = MuiGio.Now;

        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                /* Nguyên tử: TrangThai 4 -> 1. Bấm hai lần, hoặc khách vừa hủy
                   đúng lúc nhân viên bấm, thì lần thứ hai nhận 0 dòng. */
                var affected = await _db.DatChos
                    .Where(x => x.MaDatCho == maDatCho && x.TrangThai == TrangThaiDon.ChoThuTaiXe)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.TrangThai, TrangThaiDon.DaThanhToan)
                        .SetProperty(x => x.NgayThuTien, now)
                        .SetProperty(x => x.NguoiThuTien, nguoiThu)
                        .SetProperty(x => x.NgayCapNhat, now), ct);

                if (affected == 0)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaThuTien(false,
                        "Đơn đã được thu trước đó hoặc vừa bị hủy. Vui lòng tải lại trang.",
                        don.TongTien, don.MaCode);
                }

                // Ghi nhận dòng thu tiền để đối chiếu cuối ngày
                _db.ThanhToans.Add(new ThanhToan
                {
                    MaDatCho = maDatCho,
                    PhuongThuc = "TAIXE",
                    SoTien = don.TongTien,
                    MaGiaoDich = $"TX{don.MaCode}_{now:yyyyMMddHHmmss}",
                    TrangThai = 1,
                    ThoiGianTao = now,
                    ThoiGianTT = now,
                    ThongDiep = $"Thu tiền mặt tại xe bởi {nguoiThu}"
                });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                _log.LogInformation("Thu tiền mặt đơn {MaDon}: {SoTien:N0}đ bởi {NguoiThu}",
                    don.MaCode, don.TongTien, nguoiThu);

                return new KetQuaThuTien(true,
                    $"Đã thu {don.TongTien:N0}đ của đơn {don.MaCode}.", don.TongTien, don.MaCode);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    public async Task<ChiTietHuyDon?> XemTruocHuyAsync(int maDatCho, int maKhachHang,
                                                       CancellationToken ct = default)
    {
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDi)
            .Include(x => x.Chuyen).ThenInclude(c => c.Tuyen).ThenInclude(t => t.BenDen)
            .Include(x => x.DsVe).ThenInclude(v => v.Ghe)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho && x.MaKhachHang == maKhachHang, ct);

        if (don is null) return null;

        var khoiHanh = don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh);

        /* Đơn thu tiền tại xe chưa thu đồng nào -> huỷ không có gì để hoàn.
           Không được chạy qua bảng phí, nếu không màn hình sẽ hứa hoàn 70-100%
           số tiền mà khách chưa hề trả. */
        if (don.TrangThai == TrangThaiDon.ChoThuTaiXe)
            return new ChiTietHuyDon(don, new KetQuaHoanTien(
                khoiHanh > MuiGio.Now, don.TongTien, 0, 0,
                "Đơn trả tiền tại xe — chưa thu tiền nên không có khoản hoàn."));

        var hoan = ChinhSachHoanTien.Tinh(khoiHanh, don.TongTien, MuiGio.Now);

        return new ChiTietHuyDon(don, hoan);
    }

    public Task<KetQuaHuyDon> HuyDonAsync(int maDatCho, int maKhachHang, string? lyDo,
                                          CancellationToken ct = default)
        => HuyDonCoreAsync(maDatCho, maKhachHang, lyDo, hoanToanPhan: false, ct);

    public Task<KetQuaHuyDon> HuyDonAdminAsync(int maDatCho, string? lyDo,
                                               bool hoanToanPhan = true,
                                               CancellationToken ct = default)
        => HuyDonCoreAsync(maDatCho, null, lyDo, hoanToanPhan, ct);

    private async Task<KetQuaHuyDon> HuyDonCoreAsync(int maDatCho, int? maKhachHang,
                                                     string? lyDo, bool hoanToanPhan,
                                                     CancellationToken ct)
    {
        // maKhachHang = null -> quản trị, được hủy mọi đơn
        var don = await _db.DatChos.AsNoTracking()
            .Include(x => x.Chuyen)
            .FirstOrDefaultAsync(x => x.MaDatCho == maDatCho
                && (maKhachHang == null || x.MaKhachHang == maKhachHang), ct);

        if (don is null)
            return new KetQuaHuyDon(false, maKhachHang is null
                ? "Không tìm thấy đơn hàng."
                : "Không tìm thấy đơn hàng của bạn.");

        if (TrangThaiDon.DaKetThuc(don.TrangThai))
            return new KetQuaHuyDon(false,
                don.TrangThai == TrangThaiDon.KhongDen
                    ? "Đơn này đã được đánh dấu khách không đến."
                    : "Đơn hàng này đã được hủy trước đó.",
                MaDon: don.MaCode);

        var now = MuiGio.Now;
        var khoiHanh = don.Chuyen.NgayDi.ToDateTime(don.Chuyen.GioKhoiHanh);
        KetQuaHoanTien hoan;

        if (hoanToanPhan && don.TrangThai == 1)
        {
            // Nhà xe chủ động hủy: hoàn 100%, không áp bảng phí theo giờ
            hoan = new KetQuaHoanTien(true, don.TongTien, don.TongTien, 100,
                "Chuyến bị nhà xe hủy — hoàn toàn bộ tiền vé.");
        }
        else if (don.TrangThai == TrangThaiDon.ChoThuTaiXe)
        {
            /* Đơn thu tiền tại xe: chưa có đồng nào trong hệ thống nên hủy không
               cần hoàn tiền. Nhưng khách hủy sau giờ chạy thì không còn nghĩa lý —
               đó là "không đến", do quản trị đánh dấu. */
            if (khoiHanh <= now)
                return new KetQuaHuyDon(false,
                    "Chuyến đã khởi hành. Đơn trả tiền tại xe không thể hủy sau giờ chạy.",
                    MaDon: don.MaCode);

            hoan = new KetQuaHoanTien(true, don.TongTien, 0, 0,
                "Đơn trả tiền tại xe — hủy trước giờ chạy, không phát sinh hoàn tiền.");
        }
        else if (don.TrangThai != 1)
        {
            /* Đơn CHƯA thanh toán online: không có đồng nào để hoàn nên luôn hủy
               được, kể cả khi chuyến đã khởi hành. Trước đây đơn loại này bị bảng
               phí từ chối và bị bỏ qua im lặng, nằm lại mãi trên chuyến đã hủy. */
            hoan = new KetQuaHoanTien(true, don.TongTien, 0, 0,
                "Đơn chưa thanh toán — hủy không phát sinh hoàn tiền.");
        }
        else
        {
            hoan = ChinhSachHoanTien.Tinh(khoiHanh, don.TongTien, now);

            if (!hoan.ConHuyDuoc)
                return new KetQuaHuyDon(false, hoan.MoTa, MaDon: don.MaCode);
        }

        var daThanhToan = don.TrangThai == 1;
        var trangThaiCu = don.TrangThai;

        // DbContext cấu hình EnableRetryOnFailure -> transaction tự mở bắt buộc
        // phải chạy trong execution strategy, nếu không EF ném
        // "does not support user-initiated transactions".
        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();      // bắt buộc khi bị retry

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                /* Cập nhật CÓ ĐIỀU KIỆN: hai tab/thiết bị bấm hủy cùng lúc thì chỉ
                   một bên thắng, bên kia thấy affected = 0 và báo đã hủy rồi. */
                var affected = await _db.DatChos
                    .Where(x => x.MaDatCho == maDatCho && x.TrangThai == trangThaiCu)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.TrangThai, (byte)2)
                        .SetProperty(x => x.NgayCapNhat, now)
                        .SetProperty(x => x.NgayHuy, now)
                        .SetProperty(x => x.SoTienHoan, daThanhToan ? hoan.SoTienHoan : 0m)
                        .SetProperty(x => x.LyDoHuy, string.IsNullOrWhiteSpace(lyDo)
                            ? null : lyDo.Trim()), ct);

                if (affected == 0)
                {
                    await tx.RollbackAsync(ct);
                    return new KetQuaHuyDon(false, "Đơn hàng vừa được thay đổi. Vui lòng tải lại trang.",
                        MaDon: don.MaCode);
                }

                // Vé -> 3 (hủy); trigger TR_Ve_DongBoTrangThaiGhe tự nhả ghế về trống
                await _db.Ves
                    .Where(v => v.MaDatCho == maDatCho && v.TrangThai != 3)
                    .ExecuteUpdateAsync(s => s.SetProperty(v => v.TrangThai, (byte)3), ct);

                /* Giao dịch thanh toán KHÔNG đánh dấu hoàn ở đây: phải gọi cổng
                   thanh toán trước, chỉ khi cổng xác nhận mới chuyển sang trạng
                   thái 3 (xem PaymentService.HoanTienAsync). Nếu cổng lỗi thì
                   giao dịch giữ nguyên "đã thanh toán" để còn đối soát/hoàn tay. */

                await tx.CommitAsync(ct);

                _log.LogInformation("Hủy đơn {MaDon}: đã TT={DaTT}, hoàn {Hoan:N0}đ ({PhanTram}%)",
                    don.MaCode, daThanhToan, hoan.SoTienHoan, hoan.PhanTram);

                var thongDiep = daThanhToan
                    ? hoan.SoTienHoan > 0
                        ? $"Đã hủy đơn {don.MaCode}. Hoàn lại {hoan.SoTienHoan:N0}đ ({hoan.PhanTram}%) vào tài khoản thanh toán trong 3–5 ngày làm việc."
                        : $"Đã hủy đơn {don.MaCode}. Đơn hủy sát giờ khởi hành nên không được hoàn tiền."
                    : $"Đã hủy đơn {don.MaCode}. Đơn chưa thanh toán nên không phát sinh hoàn tiền.";

                return new KetQuaHuyDon(true, thongDiep, hoan.SoTienHoan,
                    daThanhToan ? hoan.PhanTram : 0, don.MaCode,
                    CanHoanTien: daThanhToan && hoan.SoTienHoan > 0);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        });
    }

    /* ------------------------------------------------------------------ */

    /// <summary>
    /// Mã đơn hiển thị cho khách: BK + yyMMdd + 12 ký tự hex ngẫu nhiên (20 ký tự,
    /// vừa đúng cột VARCHAR(20)). Bản cũ cắt còn 17 ký tự nên chỉ còn 7 hex — đủ
    /// ngắn để trùng mã giữa các đơn trong cùng ngày.
    /// </summary>
    private static string TaoMaDon(DateTime now)
        => $"BK{now:yyMMdd}{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";

    private static bool LaLoiTrungKhoa(DbUpdateException ex)
        => ex.InnerException is SqlException sql && sql.Number is 2601 or 2627;

    /// <summary>Cắt khoảng trắng + giới hạn độ dài trước khi ghi vào cột NVARCHAR.</summary>
    private static string? Cat(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length <= max ? t : t[..max];
    }
}

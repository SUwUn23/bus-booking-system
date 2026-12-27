/* =============================================================================
   26 — SEED ĐƠN DEMO CHO CÁC CHUYẾN SẮP TỚI

   VÌ SAO CẦN:
     Toàn bộ đơn trong DB đều nằm trên chuyến quá khứ (26/04 → 05/11/2026).
     Lịch 21 ngày sinh bằng script 13 không có đơn nào, nên dashboard hiển thị
     tỷ lệ lấp đầy 0% trên mọi ngày và biểu đồ doanh thu trống ở T11–T12.

   ⚠️ ĐÂY LÀ DỮ LIỆU MÔ PHỎNG, KHÔNG PHẢI DOANH THU THẬT.
     Phải ghi rõ điều này trong báo cáo đồ án. Muốn xóa sạch: chạy 27_xoa_don_demo.sql.

   CÁCH HOẠT ĐỘNG:
     - Chỉ đụng chuyến có NgayDi từ hôm nay tới +21 ngày và TrangThai = 1.
     - Mỗi chuyến nhắm một tỉ lệ lấp đầy 15–85% (cuối tuần cao hơn), nên biểu đồ
       có đường cong thật thay vì một mức phẳng.
     - Trạng thái đơn: ~80% đã thanh toán · ~12% thu tiền tại xe · ~8% đã huỷ.
     - Ngày đặt trải trong 45 ngày gần nhất, giờ hành chính -> doanh thu rơi vào
       T10/T11/T12 nên biểu đồ doanh thu có dữ liệu ở các tháng đang trống.

   TRẠNG THÁI GHẾ DO TRIGGER QUYẾT ĐỊNH, KHÔNG GHI TAY:
     TR_Ve_DongBoTrangThaiGhe suy trạng thái ghế từ vé —
     vé TrangThai=1 -> ghế 2 (đã bán), vé 0 -> ghế 1 (đang giữ), không còn vé
     sống -> ghế 0 (trống). Vì vậy script chỉ chèn Vé, không UPDATE ghế.

   CHẠY LẠI NHIỀU LẦN ĐƯỢC: mỗi đơn tạo ra được ghi vào dbo._SeedDemo để lần
   chạy sau không nhân đôi dữ liệu (chạy 27 để dọn trước nếu muốn seed lại).
   ============================================================================= */

USE BusBooking;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

/* Bảng đánh dấu: chỉ những đơn do script này tạo mới nằm ở đây, nhờ vậy
   27_xoa_don_demo.sql xóa đúng chúng và không đụng đơn thật. */
IF OBJECT_ID('dbo._SeedDemo') IS NULL
BEGIN
    CREATE TABLE dbo._SeedDemo
    (
        MaDatCho INT      NOT NULL PRIMARY KEY,
        NgaySeed DATETIME2 NOT NULL CONSTRAINT DF_SeedDemo_NgaySeed DEFAULT SYSDATETIME()
    );
END;
GO

/* CHẶN CHẠY LẶP: script này luôn TẠO MỚI đơn, không kiểm tra trùng. Không có
   chốt này thì chạy lần hai sẽ nhân đôi toàn bộ dữ liệu. */
IF EXISTS (SELECT 1 FROM dbo._SeedDemo)
BEGIN
    PRINT 'Đã có dữ liệu seed từ lần trước. Chạy 27_xoa_don_demo.sql trước rồi seed lại.';
    RETURN;
END;

DECLARE @homNay  DATE     = CAST(GETDATE() AS DATE);
DECLARE @denNgay DATE     = DATEADD(DAY, 21, @homNay);
DECLARE @now     DATETIME2 = SYSDATETIME();

/* MẬT ĐỘ SEED — chỉnh hai số này nếu muốn đậm/nhạt hơn.
   Càng cao thì biểu đồ lấp đầy càng rõ, nhưng doanh thu T11–T12 càng chênh với
   các tháng cũ (dữ liệu cũ chỉ 31–128 triệu/tháng, vốn là dữ liệu demo sơ sài).
   10–32 cho biểu đồ doanh thu còn đọc được; 40–55 thì lấp đầy đẹp hơn nhưng
   cột T4–T9 bị bóp thành vạch. */
DECLARE @tiLeMin INT = 10;
DECLARE @tiLeMax INT = 32;

DECLARE @maChuyen INT, @ngayDi DATE, @gheTrong INT, @tiLe INT, @mucTieu INT;
DECLARE @maKh INT, @soGhe INT, @maDon INT, @tongTien DECIMAL(18, 0);
DECLARE @ngayDat DATETIME2, @maCode VARCHAR(20), @trangThai TINYINT, @phuongThuc TINYINT;

DECLARE @ghe TABLE (MaGhe INT PRIMARY KEY, GiaVe DECIMAL(18, 0));

DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT c.MaChuyen,
           c.NgayDi,
           (SELECT COUNT(*) FROM dbo.ChuyenXe_Ghe g
             WHERE g.MaChuyen = c.MaChuyen AND g.TrangThai = 0)
      FROM dbo.ChuyenXe c
     WHERE c.NgayDi BETWEEN @homNay AND @denNgay
       AND c.TrangThai = 1
     ORDER BY c.NgayDi, c.MaChuyen;

OPEN cur;
FETCH NEXT FROM cur INTO @maChuyen, @ngayDi, @gheTrong;

WHILE @@FETCH_STATUS = 0
BEGIN
    /* Tỉ lệ mục tiêu 15–79%, cuối tuần cộng thêm. Dùng CHECKSUM thay RAND vì
       RAND() trong cùng một câu lệnh trả về cùng một giá trị. */
    SET @tiLe = @tiLeMin + ABS(CHECKSUM(@maChuyen, @ngayDi)) % (@tiLeMax - @tiLeMin + 1);
    IF DATEPART(WEEKDAY, @ngayDi) IN (1, 7) SET @tiLe = @tiLe + 6;
    IF @tiLe > @tiLeMax SET @tiLe = @tiLeMax;

    SET @mucTieu = CAST(@gheTrong * @tiLe / 100.0 AS INT);

    WHILE @mucTieu > 0
    BEGIN
        SET @soGhe = 1 + ABS(CHECKSUM(NEWID())) % 4;
        IF @soGhe > @mucTieu SET @soGhe = @mucTieu;

        DELETE FROM @ghe;

        INSERT INTO @ghe (MaGhe, GiaVe)
        SELECT TOP (@soGhe) g.MaGhe, g.GiaVe
          FROM dbo.ChuyenXe_Ghe g
         WHERE g.MaChuyen = @maChuyen
           AND g.TrangThai = 0
         ORDER BY NEWID();

        SET @soGhe = (SELECT COUNT(*) FROM @ghe);
        IF @soGhe = 0 BREAK;                 -- chuyến đã kín

        SELECT TOP 1 @maKh = MaKhachHang FROM dbo.KhachHang ORDER BY NEWID();

        SET @tongTien = (SELECT SUM(GiaVe) FROM @ghe);

        /* Ngày đặt: 0–45 ngày trước, ép về giờ hành chính 8h–19h. */
        SET @ngayDat = DATEADD(HOUR,
                               8 + ABS(CHECKSUM(NEWID())) % 12,
                               CAST(CAST(DATEADD(DAY, -(ABS(CHECKSUM(NEWID())) % 45), @now) AS DATE) AS DATETIME2));

        SET @maCode = 'BK' + FORMAT(@ngayDat, 'yyMMdd')
                    + UPPER(LEFT(REPLACE(CONVERT(VARCHAR(36), NEWID()), '-', ''), 12));

        /* 0–79 đã thanh toán · 80–91 thu tại xe · 92–99 đã huỷ */
        DECLARE @r INT = ABS(CHECKSUM(NEWID())) % 100;
        SET @trangThai  = CASE WHEN @r < 80 THEN 1 WHEN @r < 92 THEN 4 ELSE 2 END;
        SET @phuongThuc = CASE WHEN @trangThai = 4 THEN 2 ELSE 1 END;

        INSERT INTO dbo.DatCho
            (MaCode, MaKhachHang, MaChuyen, SoLuongVe, TongTien,
             PhuongThucThanhToan, TrangThai, HetHanThanhToan, NgayTao)
        VALUES
            (@maCode, @maKh, @maChuyen, @soGhe, @tongTien,
             @phuongThuc, @trangThai, DATEADD(MINUTE, 10, @ngayDat), @ngayDat);

        SET @maDon = CAST(SCOPE_IDENTITY() AS INT);
        INSERT INTO dbo._SeedDemo (MaDatCho) VALUES (@maDon);

        /* Gắn ghế vào đơn TRƯỚC khi chèn vé: trigger giữ nguyên MaDatChoGiu khi
           còn vé sống, nên ghi sau sẽ an toàn hơn — nhưng ghi trước để đơn huỷ
           cũng có dấu vết rồi trigger tự xoá đi. */
        UPDATE g
           SET g.MaDatChoGiu = @maDon
          FROM dbo.ChuyenXe_Ghe g
          JOIN @ghe t ON t.MaGhe = g.MaGhe
         WHERE g.MaChuyen = @maChuyen;

        /* Vé: đơn huỷ -> 3 (trigger nhả ghế), còn lại -> 1 (trigger đánh dấu đã bán). */
        INSERT INTO dbo.Ve
            (MaDatCho, MaChuyen, MaGhe, MaKhachHang, GiaVe, TrangThai, NgayTao)
        SELECT @maDon, @maChuyen, t.MaGhe, @maKh, t.GiaVe,
               CASE WHEN @trangThai = 2 THEN 3 ELSE 1 END,
               @ngayDat
          FROM @ghe t;

        /* Chỉ đơn đã thanh toán mới sinh giao dịch — đơn thu tại xe cố ý KHÔNG có,
           đúng như nghiệp vụ (chưa ghi nhận doanh thu). */
        IF @trangThai = 1
        BEGIN
            INSERT INTO dbo.ThanhToan
                (MaDatCho, PhuongThuc, SoTien, MaGiaoDich, TrangThai, ThoiGianTao, ThoiGianTT)
            VALUES
                (@maDon, 'VNPAY', @tongTien,
                 @maCode + '_' + FORMAT(@ngayDat, 'yyyyMMddHHmmss'),
                 1, @ngayDat, DATEADD(MINUTE, 3, @ngayDat));
        END

        SET @mucTieu = @mucTieu - @soGhe;
        SET @gheTrong = @gheTrong - @soGhe;
    END

    FETCH NEXT FROM cur INTO @maChuyen, @ngayDi, @gheTrong;
END

CLOSE cur;
DEALLOCATE cur;

/* ---------------------------------------------------------------------------
   Đơn CHỜ THANH TOÁN — để khối "Vé chưa thanh toán" có số thật.
   Hạn giữ chỗ đặt +2 giờ (không phải +10 phút) để không bị job hết hạn dọn mất
   trong lúc trình bày. Vé ở trạng thái 0 -> trigger giữ ghế ở trạng thái 1.
   --------------------------------------------------------------------------- */
DECLARE @i INT = 0;
DECLARE @maChuyenC INT, @gheC INT, @maKhC INT, @maDonC INT, @soGheC INT,
        @tongTienC DECIMAL(18, 0), @maCodeC VARCHAR(20), @ngayDatC DATETIME2;
DECLARE @gheC2 TABLE (MaGhe INT PRIMARY KEY, GiaVe DECIMAL(18, 0));

WHILE @i < 25
BEGIN
    SELECT TOP 1 @maChuyenC = c.MaChuyen
      FROM dbo.ChuyenXe c
     WHERE c.NgayDi BETWEEN @homNay AND @denNgay AND c.TrangThai = 1
       AND (SELECT COUNT(*) FROM dbo.ChuyenXe_Ghe g
             WHERE g.MaChuyen = c.MaChuyen AND g.TrangThai = 0) >= 4
     ORDER BY NEWID();


    IF @maChuyenC IS NOT NULL
    BEGIN
        SET @soGheC = 1 + ABS(CHECKSUM(NEWID())) % 3;

        DELETE FROM @gheC2;
        INSERT INTO @gheC2 (MaGhe, GiaVe)
        SELECT TOP (@soGheC) g.MaGhe, g.GiaVe
          FROM dbo.ChuyenXe_Ghe g
         WHERE g.MaChuyen = @maChuyenC AND g.TrangThai = 0
         ORDER BY NEWID();

        SET @soGheC = (SELECT COUNT(*) FROM @gheC2);


        IF @soGheC > 0
        BEGIN
            SELECT TOP 1 @maKhC = MaKhachHang FROM dbo.KhachHang ORDER BY NEWID();
            SET @tongTienC = (SELECT SUM(GiaVe) FROM @gheC2);
            SET @ngayDatC  = DATEADD(MINUTE, -(ABS(CHECKSUM(NEWID())) % 300), @now);

            SET @maCodeC = 'BK' + FORMAT(@ngayDatC, 'yyMMdd')
                         + UPPER(LEFT(REPLACE(CONVERT(VARCHAR(36), NEWID()), '-', ''), 12));

            INSERT INTO dbo.DatCho
                (MaCode, MaKhachHang, MaChuyen, SoLuongVe, TongTien,
                 PhuongThucThanhToan, TrangThai, HetHanThanhToan, NgayTao)
            VALUES
                (@maCodeC, @maKhC, @maChuyenC, @soGheC, @tongTienC,
                 1, 0, DATEADD(HOUR, 2, @now), @ngayDatC);

            SET @maDonC = CAST(SCOPE_IDENTITY() AS INT);
            INSERT INTO dbo._SeedDemo (MaDatCho) VALUES (@maDonC);

            UPDATE g SET g.MaDatChoGiu = @maDonC
              FROM dbo.ChuyenXe_Ghe g JOIN @gheC2 t ON t.MaGhe = g.MaGhe
             WHERE g.MaChuyen = @maChuyenC;

            INSERT INTO dbo.Ve
                (MaDatCho, MaChuyen, MaGhe, MaKhachHang, GiaVe, TrangThai, NgayTao)
            SELECT @maDonC, @maChuyenC, t.MaGhe, @maKhC, t.GiaVe, 0, @ngayDatC
              FROM @gheC2 t;
        END
    END

    SET @i = @i + 1;
    SET @maChuyenC = NULL;
END
GO

/* ------------------------------- Kiểm tra ------------------------------- */
PRINT '--- Tổng hợp sau khi seed ---';

SELECT COUNT(*) AS so_don_demo,
       SUM(CASE WHEN d.TrangThai = 1 THEN 1 ELSE 0 END) AS da_thanh_toan,
       SUM(CASE WHEN d.TrangThai = 4 THEN 1 ELSE 0 END) AS thu_tai_xe,
       SUM(CASE WHEN d.TrangThai = 2 THEN 1 ELSE 0 END) AS da_huy,
       SUM(d.TongTien) AS tong_tien
  FROM dbo.DatCho d
  JOIN dbo._SeedDemo s ON s.MaDatCho = d.MaDatCho;

SELECT TOP 10 c.NgayDi,
       COUNT(DISTINCT g.MaChuyen) AS so_chuyen,
       SUM(CASE WHEN g.TrangThai = 2 THEN 1 ELSE 0 END) AS ghe_da_ban,
       COUNT(*) AS tong_ghe,
       CAST(100.0 * SUM(CASE WHEN g.TrangThai = 2 THEN 1 ELSE 0 END) / COUNT(*) AS DECIMAL(5, 1)) AS ti_le
  FROM dbo.ChuyenXe_Ghe g
  JOIN dbo.ChuyenXe c ON c.MaChuyen = g.MaChuyen
 WHERE c.NgayDi BETWEEN CAST(GETDATE() AS DATE) AND DATEADD(DAY, 21, CAST(GETDATE() AS DATE))
 GROUP BY c.NgayDi
 ORDER BY c.NgayDi;
GO

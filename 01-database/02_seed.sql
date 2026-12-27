/* =============================================================================
   DỮ LIỆU MẪU - chạy sau 01_schema.sql
   Bao gồm:
     - Danh mục: bến xe, tuyến, xe, ghế, khách hàng
     - Chuyến xe cho 7 ngày tới (để tìm kiếm / đặt vé có dữ liệu)
     - Lịch sử 6 tháng: chuyến + vé + thanh toán (để dashboard có số liệu)
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
GO

/* ---------- 1. Bến xe ---------- */
INSERT INTO dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
 (N'SGN', N'Bến xe Miền Đông',     N'TP. Hồ Chí Minh',   N'292 Đinh Bộ Lĩnh, Bình Thạnh'),
 (N'DLT', N'Bến xe Đà Lạt',        N'Lâm Đồng',          N'01 Tô Hiến Thành, TP. Đà Lạt'),
 (N'NTR', N'Bến xe Nha Trang',     N'Khánh Hòa',         N'58/23 Thái Nguyên, Nha Trang'),
 (N'VTU', N'Bến xe Vũng Tàu',      N'Bà Rịa - Vũng Tàu', N'52 Nam Kỳ Khởi Nghĩa'),
 (N'CTH', N'Bến xe Cần Thơ',       N'Cần Thơ',           N'91B Trần Quang Diệu');
GO

/* ---------- 2. Tuyến ---------- */
INSERT INTO dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut) VALUES
 (N'SGN-DLT', N'Sài Gòn - Đà Lạt',    1, 2, 308.0, 420),
 (N'SGN-NTR', N'Sài Gòn - Nha Trang', 1, 3, 435.0, 540),
 (N'SGN-VTU', N'Sài Gòn - Vũng Tàu',  1, 4, 125.0, 150),
 (N'DLT-NTR', N'Đà Lạt - Nha Trang',  2, 3, 140.0, 210),
 (N'SGN-CTH', N'Sài Gòn - Cần Thơ',   1, 5, 170.0, 210);
GO

/* ---------- 3. Xe ---------- */
INSERT INTO dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe) VALUES
 (N'51B-123.45', N'Giường nằm 40 chỗ', 2, 40),
 (N'51B-678.90', N'Limousine 22 chỗ',  1, 22),
 (N'49B-111.22', N'Giường nằm 40 chỗ', 2, 40),
 (N'65B-333.44', N'Giường nằm 34 chỗ', 2, 34);
GO

/* ---------- 4. Sinh ghế cho từng xe ---------- */
;WITH So AS (
    SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT  x.MaXe,
        CONCAT(CASE WHEN s.n <= 20 THEN 'A' ELSE 'B' END,
               RIGHT('0' + CAST(((s.n - 1) % 20) + 1 AS VARCHAR(2)), 2)),
        CASE WHEN x.SoTang = 1 THEN 1 WHEN s.n <= 20 THEN 1 ELSE 2 END,
        s.n,
        CASE WHEN ((s.n - 1) % 20) + 1 <= 4 THEN 2 ELSE 1 END   -- 4 ghế VIP mỗi tầng
FROM dbo.Xe AS x
CROSS JOIN So AS s
WHERE s.n <= x.SoGhe;
GO

/* ---------- 5. Khách hàng ---------- */
INSERT INTO dbo.KhachHang (HoTen, SoDienThoai, Email, DiaChi) VALUES
 (N'Nguyễn Văn An',   N'0901234567', N'an.nguyen@example.com',   N'Quận 1, TP.HCM'),
 (N'Trần Thị Bình',   N'0912345678', N'binh.tran@example.com',   N'Quận 3, TP.HCM'),
 (N'Lê Hoàng Cường',  N'0987654321', N'cuong.le@example.com',    N'TP. Đà Lạt'),
 (N'Phạm Thu Hà',     N'0905556667', N'ha.pham@example.com',     N'TP. Nha Trang'),
 (N'Võ Minh Khoa',    N'0938111222', N'khoa.vo@example.com',     N'TP. Vũng Tàu'),
 (N'Đặng Thị Lan',    N'0977333444', N'lan.dang@example.com',    N'TP. Cần Thơ');
GO

/* ---------- 6. Chuyến xe cho 7 NGÀY TỚI ----------
   Trigger TR_ChuyenXe_SinhGhe tự sinh sơ đồ ghế cho từng chuyến.        */
DECLARE @d INT = 0;
DECLARE @ngay DATE;
DECLARE @goc DATETIME2(0);

WHILE @d <= 6
BEGIN
    SET @ngay = DATEADD(DAY, @d, CAST(GETDATE() AS DATE));
    SET @goc  = CAST(@ngay AS DATETIME2(0));

    INSERT INTO dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
    VALUES
      (1, 1, @ngay, N'07:00', DATEADD(MINUTE, 420, DATEADD(HOUR,  7, @goc)), 290000, 1),
      (1, 3, @ngay, N'13:30', DATEADD(MINUTE, 420, DATEADD(HOUR, 13, @goc)), 310000, 1),
      (1, 2, @ngay, N'22:00', DATEADD(MINUTE, 420, DATEADD(HOUR, 22, @goc)), 350000, 1),
      (2, 2, @ngay, N'08:00', DATEADD(MINUTE, 540, DATEADD(HOUR,  8, @goc)), 420000, 1),
      (2, 4, @ngay, N'20:30', DATEADD(MINUTE, 540, DATEADD(HOUR, 20, @goc)), 390000, 1),
      (3, 2, @ngay, N'15:00', DATEADD(MINUTE, 150, DATEADD(HOUR, 15, @goc)), 180000, 1),
      (4, 1, @ngay, N'06:30', DATEADD(MINUTE, 210, DATEADD(HOUR,  6, @goc)), 250000, 1),
      (5, 4, @ngay, N'09:00', DATEADD(MINUTE, 210, DATEADD(HOUR,  9, @goc)), 220000, 1);

    SET @d += 1;
END;
GO

/* ---------- 7. LỊCH SỬ 6 THÁNG ----------
   Tạo chuyến trong quá khứ để dashboard có doanh thu theo tháng.          */
DECLARE @h INT = 180;
DECLARE @ngayCu DATE;

WHILE @h >= 1
BEGIN
    IF @h % 4 = 0
    BEGIN
        SET @ngayCu = DATEADD(DAY, -@h, CAST(GETDATE() AS DATE));

        INSERT INTO dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
        VALUES
          (1, 1, @ngayCu, N'07:00', DATEADD(MINUTE, 420, CAST(@ngayCu AS DATETIME2)), 270000, 3),
          (2, 2, @ngayCu, N'08:00', DATEADD(MINUTE, 540, CAST(@ngayCu AS DATETIME2)), 400000, 3),
          (3, 2, @ngayCu, N'15:00', DATEADD(MINUTE, 150, CAST(@ngayCu AS DATETIME2)), 170000, 3);
    END
    SET @h -= 1;
END;
GO

/* ---------- 8. Bán vé cho các chuyến đã chạy ----------
   Mỗi chuyến bán 35% - 85% số ghế, gom 2 vé / đơn.                       */
;WITH Nguon AS (
    SELECT  g.MaChuyenGhe, g.MaChuyen, g.MaGhe, g.GiaVe,
            ROW_NUMBER() OVER (PARTITION BY g.MaChuyen
                               ORDER BY CHECKSUM(NEWID(), g.MaGhe)) AS rn,
            COUNT(*) OVER (PARTITION BY g.MaChuyen) AS TongGhe,
            -- tỉ lệ bán cố định theo từng chuyến (35% - 85%)
            0.35 + 0.50 * (ABS(CHECKSUM(g.MaChuyen)) % 100) / 100.0 AS TiLe
    FROM    dbo.ChuyenXe_Ghe AS g
    JOIN    dbo.ChuyenXe AS c ON c.MaChuyen = g.MaChuyen
    WHERE   c.NgayDi < CAST(GETDATE() AS DATE)
),
BanDuoc AS (
    SELECT  *, (rn - 1) / 2 AS LoDon
    FROM    Nguon
    WHERE   rn <= CAST(TongGhe * TiLe AS INT)
)
SELECT * INTO #Ban FROM BanDuoc;
GO

INSERT INTO dbo.DatCho (MaCode, MaKhachHang, MaChuyen, SoLuongVe, TongTien,
                        TrangThai, HetHanThanhToan, NgayTao)
SELECT  'HD' + CAST(b.MaChuyen AS VARCHAR(8)) + '-' + CAST(b.LoDon AS VARCHAR(4)),
        1 + ABS(CHECKSUM(NEWID())) % 6,
        b.MaChuyen,
        COUNT(*),
        SUM(b.GiaVe),
        1,
        NULL,
        DATEADD(HOUR, 9, CAST(c.NgayDi AS DATETIME2))    -- đặt vé trước ngày đi
FROM    #Ban AS b
JOIN    dbo.ChuyenXe AS c ON c.MaChuyen = b.MaChuyen
GROUP BY b.MaChuyen, b.LoDon, c.NgayDi;
GO

INSERT INTO dbo.Ve (MaDatCho, MaChuyen, MaGhe, MaKhachHang,
                    TenHanhKhach, SdtHanhKhach, GiaVe, TrangThai, NgayTao)
SELECT  dc.MaDatCho, b.MaChuyen, b.MaGhe, dc.MaKhachHang,
        kh.HoTen, kh.SoDienThoai, b.GiaVe, 1, dc.NgayTao
FROM    #Ban AS b
JOIN    dbo.DatCho AS dc
        ON dc.MaCode = 'HD' + CAST(b.MaChuyen AS VARCHAR(8)) + '-' + CAST(b.LoDon AS VARCHAR(4))
JOIN    dbo.KhachHang AS kh ON kh.MaKhachHang = dc.MaKhachHang;
GO

INSERT INTO dbo.ThanhToan (MaDatCho, PhuongThuc, SoTien, MaGiaoDich,
                           MaNganHang, TrangThai, MaPhanHoi, ThongDiep,
                           ThoiGianTao, ThoiGianTT)
SELECT  dc.MaDatCho, 'VNPAY', dc.TongTien,
        'HIST' + CAST(dc.MaDatCho AS VARCHAR(20)),
        'NCB', 1, '00', N'Giao dịch thành công',
        DATEADD(MINUTE, -6, dc.NgayTao), dc.NgayTao
FROM    dbo.DatCho AS dc
WHERE   dc.MaCode LIKE 'HD%';
GO

DROP TABLE IF EXISTS #Ban;
GO

/* ---------- 9. Chốt trạng thái chuyến đã chạy ---------- */
UPDATE dbo.ChuyenXe
SET    TrangThai = 3
WHERE  NgayDi < CAST(GETDATE() AS DATE);
GO

/* ---------- 10. Kiểm tra ---------- */
SELECT 'BenXe' AS Bang, COUNT(*) AS SoDong FROM dbo.BenXe
UNION ALL SELECT 'TuyenXe',      COUNT(*) FROM dbo.TuyenXe
UNION ALL SELECT 'Xe',           COUNT(*) FROM dbo.Xe
UNION ALL SELECT 'Ghe',          COUNT(*) FROM dbo.Ghe
UNION ALL SELECT 'KhachHang',    COUNT(*) FROM dbo.KhachHang
UNION ALL SELECT 'ChuyenXe',     COUNT(*) FROM dbo.ChuyenXe
UNION ALL SELECT 'ChuyenXe_Ghe', COUNT(*) FROM dbo.ChuyenXe_Ghe
UNION ALL SELECT 'DatCho',       COUNT(*) FROM dbo.DatCho
UNION ALL SELECT 'Ve',           COUNT(*) FROM dbo.Ve
UNION ALL SELECT 'ThanhToan',    COUNT(*) FROM dbo.ThanhToan;
GO

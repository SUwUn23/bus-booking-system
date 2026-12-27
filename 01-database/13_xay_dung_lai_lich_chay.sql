/* =============================================================================
   13 — XÂY DỰNG LẠI DỮ LIỆU CHUYẾN XE & NHÀ XE THEO THỰC TẾ

   Mục tiêu:
     - Mở rộng đội xe cho từng nhà xe (đủ xe để chạy nhiều chuyến/ngày).
     - Thêm nhà xe Miền Trung (Đà Nẵng) phủ tuyến miền Trung.
     - Xóa các chuyến TƯƠNG LAI không có đơn nào (giữ chuyến đã có đơn).
     - Sinh lịch chạy 21 ngày, mỗi xe chạy tuần tự, không trùng giờ
       (thời gian bận = thời gian tuyến × 2 + 30 phút quay đầu).
     - Nhà xe phải ở một trong hai đầu tuyến (đi hoặc đến).

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 13_xay_dung_lai_lich_chay.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

USE BusBooking;
GO

/* ---------- 0. Giá chiều về Vũng Tàu cho khớp chiều đi ---------- */
UPDATE dbo.TuyenXe SET GiaVeCoBan = 160000 WHERE MaCode = 'VTU-SGN';
GO

/* ---------- 1. Nhà xe Miền Trung (Đà Nẵng) ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe WHERE MaCode = 'MT')
BEGIN
    INSERT INTO dbo.NhaXe
        (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia, TinhThanh, TrangThai)
    VALUES
        ('MT',
         N'Mi' + NCHAR(7873) + N'n Trung Express',
         N'Xe giuong nam tuyen mien Trung',
         '#0E7490', NULL, 4.6, 1540,
         NCHAR(272) + NCHAR(224) + N' N' + NCHAR(7861) + N'ng',
         1);
END;
GO

/* ---------- 2. Thêm xe cho các nhà xe ---------- */
DECLARE @t40 NVARCHAR(50) = N'Gi' + NCHAR(432) + NCHAR(7901) + N'ng n' + NCHAR(7857) + N'm 40 ch' + NCHAR(7895);
DECLARE @t34 NVARCHAR(50) = N'Gi' + NCHAR(432) + NCHAR(7901) + N'ng n' + NCHAR(7857) + N'm 34 ch' + NCHAR(7895);
DECLARE @t22 NVARCHAR(50) = N'Limousine 22 ch' + NCHAR(7895);
DECLARE @t45 NVARCHAR(50) = N'Gh' + NCHAR(7871) + N' ng' + NCHAR(7891) + N'i 45 ch' + NCHAR(7895);

CREATE TABLE #xe
(
    BienSo     VARCHAR(15),
    LoaiXe     NVARCHAR(50),
    SoTang     TINYINT,
    SoGhe      SMALLINT,
    VipMoiTang TINYINT,
    MaNhaXe    VARCHAR(20)
);

INSERT INTO #xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, MaNhaXe) VALUES
-- Phương Nam (TP.HCM) -> 12 xe
('51B-123.46', @t40, 2, 40, 0, 'PN'),
('51B-123.47', @t40, 2, 40, 0, 'PN'),
('51B-123.48', @t40, 2, 40, 0, 'PN'),
('51B-123.49', @t34, 2, 34, 0, 'PN'),
('51B-123.50', @t34, 2, 34, 0, 'PN'),
('51B-123.51', @t22, 1, 22, 0, 'PN'),
('51B-123.52', @t22, 1, 22, 0, 'PN'),
('51B-123.53', @t40, 2, 40, 0, 'PN'),
('51B-123.54', @t40, 2, 40, 0, 'PN'),
('51B-123.55', @t45, 1, 45, 0, 'PN'),
('51B-123.56', @t45, 1, 45, 0, 'PN'),
-- Hải Vân (TP.HCM) -> 10 xe
('51B-678.91', @t22, 1, 22, 0, 'HV'),
('51B-678.92', @t22, 1, 22, 0, 'HV'),
('51B-678.93', @t22, 1, 22, 0, 'HV'),
('51B-678.94', @t40, 2, 40, 0, 'HV'),
('51B-678.95', @t40, 2, 40, 0, 'HV'),
('51B-678.96', @t34, 2, 34, 0, 'HV'),
('51B-678.97', @t34, 2, 34, 0, 'HV'),
('51B-678.98', @t45, 1, 45, 0, 'HV'),
('51B-678.99', @t45, 1, 45, 0, 'HV'),
-- Cao Nguyên (Lâm Đồng) -> 6 xe
('49B-111.23', @t40, 2, 40, 0, 'CN'),
('49B-111.24', @t40, 2, 40, 0, 'CN'),
('49B-111.25', @t34, 2, 34, 0, 'CN'),
('49B-111.26', @t34, 2, 34, 0, 'CN'),
('49B-111.27', @t22, 1, 22, 0, 'CN'),
-- Đồng Bằng (Cần Thơ) -> 4 xe
('65B-333.45', @t34, 2, 34, 0, 'DB'),
('65B-333.46', @t40, 2, 40, 0, 'DB'),
('65B-333.47', @t22, 1, 22, 0, 'DB'),
-- Thăng Long (Hà Nội) -> 8 xe
('29B-100.04', @t40, 2, 40, 0, 'TL'),
('29B-100.05', @t40, 2, 40, 0, 'TL'),
('29B-100.06', @t34, 2, 34, 0, 'TL'),
('29B-100.07', @t34, 2, 34, 0, 'TL'),
('29B-100.08', @t22, 1, 22, 0, 'TL'),
-- Tây Nguyên (Đắk Lắk) -> 4 xe
('47B-200.04', @t40, 2, 40, 0, 'TNG'),
-- Đông Bắc (Hải Phòng) -> 4 xe
('15B-300.04', @t45, 1, 45, 0, 'DBL'),
-- Hồng Hà (Hà Nội) -> 6 xe
('29B-400.03', @t40, 2, 40, 0, 'HHL'),
('29B-400.04', @t40, 2, 40, 0, 'HHL'),
('29B-400.05', @t34, 2, 34, 0, 'HHL'),
('29B-400.06', @t22, 1, 22, 0, 'HHL'),
-- Miền Trung (Đà Nẵng) -> 5 xe
('43B-500.01', @t40, 2, 40, 0, 'MT'),
('43B-500.02', @t40, 2, 40, 0, 'MT'),
('43B-500.03', @t34, 2, 34, 0, 'MT'),
('43B-500.04', @t34, 2, 34, 0, 'MT'),
('43B-500.05', @t22, 1, 22, 0, 'MT');

INSERT INTO dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, TrangThai, MaNhaXe)
SELECT x.BienSo, x.LoaiXe, x.SoTang, x.SoGhe, x.VipMoiTang, 1, n.MaNhaXe
FROM #xe AS x
JOIN dbo.NhaXe AS n ON n.MaCode = x.MaNhaXe
WHERE NOT EXISTS (SELECT 1 FROM dbo.Xe AS e WHERE e.BienSo = x.BienSo);

/* ---------- 3. Sinh sơ đồ ghế cho xe mới ---------- */
;WITH so AS (
    SELECT TOP (80) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
),
g AS (
    SELECT x.MaXe, x.SoGhe, x.SoTang, x.VipMoiTang, t.tang, s.n,
           CEILING(x.SoGhe * 1.0 / x.SoTang) AS MoiTang
    FROM dbo.Xe AS x
    JOIN (SELECT 1 AS tang UNION ALL SELECT 2) AS t ON t.tang <= x.SoTang
    JOIN so AS s ON s.n <= CEILING(x.SoGhe * 1.0 / x.SoTang)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Ghe AS g2 WHERE g2.MaXe = x.MaXe)
)
INSERT INTO dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT MaXe,
       CONCAT(CHAR(64 + tang), RIGHT('0' + CAST(n AS VARCHAR(3)), 2)),
       tang, n,
       CASE WHEN n <= VipMoiTang THEN 2 ELSE 1 END
FROM g
WHERE (tang - 1) * MoiTang + n <= SoGhe;

DROP TABLE #xe;
GO

/* ---------- 4. Xóa chuyến tương lai KHÔNG có đơn nào ---------- */
DELETE g
FROM dbo.ChuyenXe_Ghe AS g
JOIN dbo.ChuyenXe AS c ON c.MaChuyen = g.MaChuyen
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND NOT EXISTS (SELECT 1 FROM dbo.DatCho AS d WHERE d.MaChuyen = c.MaChuyen);

DELETE c
FROM dbo.ChuyenXe AS c
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND NOT EXISTS (SELECT 1 FROM dbo.DatCho AS d WHERE d.MaChuyen = c.MaChuyen);
GO

/* ---------- 4b. Index tăng tốc kiểm tra xe bận ---------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_ChuyenXe_Xe_Ngay'
                 AND object_id = OBJECT_ID('dbo.ChuyenXe'))
    CREATE INDEX IX_ChuyenXe_Xe_Ngay
        ON dbo.ChuyenXe (MaXe, NgayDi)
        INCLUDE (GioKhoiHanh, MaTuyen, TrangThai);
GO

/* ---------- 5. Mẫu giờ chạy theo độ dài tuyến ---------- */
CREATE TABLE #mau (MaTuyen INT, Gio TIME(0), ThuTu INT);

INSERT INTO #mau (MaTuyen, Gio, ThuTu)
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('06:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('11:00' AS TIME(0)), 2
    UNION ALL SELECT CAST('16:00' AS TIME(0)), 3
) AS v
WHERE t.ThoiGianPhut <= 240
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('06:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('11:00' AS TIME(0)), 2
    UNION ALL SELECT CAST('20:00' AS TIME(0)), 3
) AS v
WHERE t.ThoiGianPhut BETWEEN 241 AND 540
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('07:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('20:00' AS TIME(0)), 2
) AS v
WHERE t.ThoiGianPhut BETWEEN 541 AND 1080
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (SELECT CAST('08:00' AS TIME(0)) AS Gio, 1 AS ThuTu) AS v
WHERE t.ThoiGianPhut > 1080;
GO

/* ---------- 6. Sinh lịch 21 ngày, không trùng giờ ---------- */
DECLARE @start DATE = CAST(GETDATE() AS DATE);
DECLARE @end   DATE = DATEADD(DAY, 21, @start);
DECLARE @ngay  DATE = @start;

DECLARE @maTuyen INT, @gio TIME(0), @phut INT, @gia DECIMAL(18,0);
DECLARE @startDt DATETIME2(0), @busyUntil DATETIME2(0), @maXe INT;

DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT MaTuyen, Gio FROM #mau ORDER BY ThuTu, Gio, MaTuyen;

WHILE @ngay <= @end
BEGIN
    OPEN cur;
    FETCH NEXT FROM cur INTO @maTuyen, @gio;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        SELECT @phut = ThoiGianPhut, @gia = GiaVeCoBan
        FROM dbo.TuyenXe WHERE MaTuyen = @maTuyen;

        SET @startDt = DATEADD(MINUTE,
            DATEDIFF(MINUTE, CAST('00:00' AS TIME), @gio),
            CAST(@ngay AS DATETIME2(0)));

        SET @busyUntil = DATEADD(MINUTE, (@phut * 2) + 30, @startDt);
        SET @maXe = NULL;

        SELECT TOP 1 @maXe = x.MaXe
        FROM dbo.Xe AS x
        JOIN dbo.NhaXe AS n ON n.MaNhaXe = x.MaNhaXe
        JOIN dbo.TuyenXe AS t ON t.MaTuyen = @maTuyen
        JOIN dbo.BenXe AS bd ON bd.MaBen = t.MaBenDi
        JOIN dbo.BenXe AS bn ON bn.MaBen = t.MaBenDen
        WHERE x.TrangThai = 1
          AND n.TrangThai = 1
          AND (n.TinhThanh = bd.TinhThanh OR n.TinhThanh = bn.TinhThanh)
          AND NOT EXISTS (
              SELECT 1
              FROM dbo.ChuyenXe AS c
              JOIN dbo.TuyenXe AS ct ON ct.MaTuyen = c.MaTuyen
              WHERE c.MaXe = x.MaXe
                AND c.TrangThai <> 0
                AND @startDt < DATEADD(MINUTE, (ct.ThoiGianPhut * 2) + 30,
                        DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                                CAST(c.NgayDi AS DATETIME2(0))))
                AND DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                            CAST(c.NgayDi AS DATETIME2(0))) < @busyUntil
          )
        ORDER BY x.SoGhe DESC, x.MaXe;

        IF @maXe IS NOT NULL
        BEGIN
            INSERT INTO dbo.ChuyenXe
                (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai, NgayTao)
            VALUES
                (@maTuyen, @maXe, @ngay, @gio,
                 DATEADD(MINUTE, @phut, @startDt), @gia, 1, SYSDATETIME());
        END

        FETCH NEXT FROM cur INTO @maTuyen, @gio;
    END

    CLOSE cur;
    SET @ngay = DATEADD(DAY, 1, @ngay);
END

DEALLOCATE cur;
DROP TABLE #mau;
GO

/* ---------- 7. Kiểm tra ---------- */
SELECT COUNT(*) AS SoNhaXe FROM dbo.NhaXe;
SELECT COUNT(*) AS SoXe FROM dbo.Xe;
SELECT COUNT(*) AS SoChuyenTuongLai FROM dbo.ChuyenXe
WHERE NgayDi >= CAST(GETDATE() AS DATE);

;WITH t AS (
    SELECT c.MaChuyen, c.MaXe,
           DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                   CAST(c.NgayDi AS DATETIME2(0))) AS StartDt,
           DATEADD(MINUTE, (ty.ThoiGianPhut * 2) + 30,
                   DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                           CAST(c.NgayDi AS DATETIME2(0)))) AS EndDt
    FROM dbo.ChuyenXe AS c
    JOIN dbo.TuyenXe AS ty ON ty.MaTuyen = c.MaTuyen
    WHERE c.TrangThai <> 0 AND c.NgayDi >= CAST(GETDATE() AS DATE)
),
o AS (
    SELECT *, LAG(EndDt) OVER (PARTITION BY MaXe ORDER BY StartDt) AS PrevEnd
    FROM t
)
SELECT COUNT(*) AS SoChuyenTrungGio FROM o WHERE PrevEnd IS NOT NULL AND StartDt < PrevEnd;

SELECT COUNT(*) AS SoChuyenKhacVung
FROM dbo.ChuyenXe AS c
JOIN dbo.Xe AS x ON x.MaXe = c.MaXe
LEFT JOIN dbo.NhaXe AS n ON n.MaNhaXe = x.MaNhaXe
JOIN dbo.TuyenXe AS t ON t.MaTuyen = c.MaTuyen
JOIN dbo.BenXe AS bd ON bd.MaBen = t.MaBenDi
JOIN dbo.BenXe AS bn ON bn.MaBen = t.MaBenDen
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND c.TrangThai <> 0
  AND n.TinhThanh IS NOT NULL
  AND n.TinhThanh <> bd.TinhThanh
  AND n.TinhThanh <> bn.TinhThanh;
GO

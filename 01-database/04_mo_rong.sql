/* =============================================================================
   MỞ RỘNG DỮ LIỆU — thêm bến, tuyến, nhà xe, xe và nhiều khung giờ chạy/ngày
   -----------------------------------------------------------------------------
   Số liệu tuyến (km, thời gian, giá) tham chiếu trang tuyến của vexere.com:
     Sài Gòn – Đà Lạt        318 km · 6.9 giờ · vé 189k–550k
     Sài Gòn – Nha Trang     408 km · 8.0 giờ · vé 249k–675k
     Sài Gòn – Vũng Tàu      122 km · 2.8 giờ
     Hà Nội  – Sa Pa         340 km · 5.6 giờ · vé 250k–600k
     Sài Gòn – Buôn Ma Thuột 354 km · 8.1 giờ · vé 250k–520k
     Hà Nội  – Hải Phòng      83 km · 2.5 giờ · vé 130k–250k
   Tên nhà xe là hư cấu để tránh dùng thương hiệu thật.
   Chạy sau 01_schema.sql, 02_seed.sql, 03_nhaxe.sql. Chạy lại nhiều lần được.
   ============================================================================= */
USE BusBooking;
GO
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

/* ---------------------------- 1. BẾN XE MỚI ---------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'HAN')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('HAN', N'Bến xe Mỹ Đình', N'Hà Nội', N'20 Phạm Hùng, Nam Từ Liêm, Hà Nội');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'SPA')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('SPA', N'Bến xe Sa Pa', N'Lào Cai', N'TT. Sa Pa, Lào Cai');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'BMT')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('BMT', N'Bến xe Buôn Ma Thuột', N'Đắk Lắk', N'71 Nguyễn Tất Thành, Buôn Ma Thuột');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'HPH')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('HPH', N'Bến xe Tam Bạc', N'Hải Phòng', N'1 Hồng Bàng, Hải Phòng');
GO

/* ---------------------------- 2. TUYẾN MỚI ----------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'HAN-SPA')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'HAN-SPA', N'Hà Nội - Sa Pa',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HAN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'SPA'),
           340.0, 336;

IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'SGN-BMT')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'SGN-BMT', N'Sài Gòn - Buôn Ma Thuột',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'SGN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'BMT'),
           354.0, 486;

IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'HAN-HPH')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'HAN-HPH', N'Hà Nội - Hải Phòng',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HAN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HPH'),
           83.0, 150;
GO

/* --------------------------- 3. NHÀ XE MỚI ----------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe WHERE MaCode = 'TL')
    INSERT dbo.NhaXe (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia) VALUES
     ('TL',  N'Thăng Long Express', N'Giường nằm và limousine tuyến phía Bắc',
      N'#7C3AED', N'/images/nhaxe/thang-long-800.webp', 4.6, 2874),
     ('TNG', N'Tây Nguyên Travel',  N'Chuyên tuyến Tây Nguyên, xe giường nằm mới',
      N'#BE123C', N'/images/nhaxe/tay-nguyen-800.webp', 4.4, 1163),
     ('DBL', N'Đông Bắc Lines',     N'Xe ghế ngồi và limousine tuyến Hải Phòng',
      N'#0369A1', N'/images/nhaxe/dong-bac-800.webp',   4.5, 1902),
     ('HHL', N'Hồng Hà Limousine',  N'Limousine 9 chỗ cao cấp, đưa đón tận nơi',
      N'#4D7C0F', N'/images/nhaxe/hong-ha-800.webp',    4.8, 742);

/* Mỗi nhà xe một ảnh riêng - tránh 2 nhà xe khác nhau hiện cùng một tấm ảnh
   trong kết quả tìm kiếm. */
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/thang-long-800.webp' WHERE MaCode = 'TL';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/tay-nguyen-800.webp' WHERE MaCode = 'TNG';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/dong-bac-800.webp'   WHERE MaCode = 'DBL';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/hong-ha-800.webp'    WHERE MaCode = 'HHL';
GO

/* ----------------------------- 4. XE MỚI ------------------------------- */
CREATE TABLE #xe
(
    BienSo     VARCHAR(20),
    LoaiXe     NVARCHAR(50),
    SoTang     TINYINT,
    SoGhe      SMALLINT,
    VipMoiTang SMALLINT,
    MaNhaXe    VARCHAR(20)
);

INSERT #xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, MaNhaXe) VALUES
 ('29B-100.01', N'Giường nằm 40 chỗ',  2, 40, 4, 'TL'),
 ('29B-100.02', N'Limousine 22 chỗ',   1, 22, 6, 'TL'),
 ('29B-100.03', N'Ghế ngồi 45 chỗ',    1, 45, 6, 'TL'),
 ('47B-200.01', N'Giường nằm 34 chỗ',  2, 34, 4, 'TNG'),
 ('47B-200.02', N'Giường nằm 40 chỗ',  2, 40, 4, 'TNG'),
 ('47B-200.03', N'Limousine 9 chỗ',    1,  9, 9, 'TNG'),
 ('15B-300.01', N'Limousine 22 chỗ',   1, 22, 6, 'DBL'),
 ('15B-300.02', N'Ghế ngồi 45 chỗ',    1, 45, 6, 'DBL'),
 ('15B-300.03', N'Giường nằm 34 chỗ',  2, 34, 4, 'DBL'),
 ('29B-400.01', N'Limousine 9 chỗ',    1,  9, 9, 'HHL'),
 ('29B-400.02', N'Giường nằm 40 chỗ',  2, 40, 4, 'HHL');

INSERT dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe, TrangThai, MaNhaXe)
SELECT x.BienSo, x.LoaiXe, x.SoTang, x.SoGhe, 1, n.MaNhaXe
FROM #xe AS x
JOIN dbo.NhaXe AS n ON n.MaCode = x.MaNhaXe
WHERE NOT EXISTS (SELECT 1 FROM dbo.Xe AS e WHERE e.BienSo = x.BienSo);
GO

/* ------------------- 5. SINH SƠ ĐỒ GHẾ CHO XE MỚI --------------------- */
/* Cùng quy ước với seed cũ: tầng 1 = A, tầng 2 = B; mỗi tầng VipMoiTang ghế
   đầu là VIP (LoaiGhe = 2) -> giá bán cao hơn 20% theo trigger. */
;WITH so AS (
    SELECT TOP (50) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
),
g AS (
    SELECT x.MaXe, x.SoTang, x.SoGhe, b.VipMoiTang, d.Tang, s.n AS ViTri
    FROM dbo.Xe AS x
    JOIN #xe AS b ON b.BienSo = x.BienSo
    JOIN (SELECT 1 AS Tang UNION ALL SELECT 2) AS d ON d.Tang <= x.SoTang
    JOIN so AS s ON s.n <= x.SoGhe / x.SoTang
)
INSERT dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT g.MaXe,
       CONCAT(CHAR(64 + g.Tang), RIGHT('0' + CAST(g.ViTri AS VARCHAR(3)), 2)),
       g.Tang, g.ViTri,
       CASE WHEN g.ViTri <= g.VipMoiTang THEN 2 ELSE 1 END
FROM g
WHERE NOT EXISTS (SELECT 1 FROM dbo.Ghe AS gg WHERE gg.MaXe = g.MaXe);
GO

/* --------------------- 6. LỊCH CHẠY CỐ ĐỊNH THEO TUYẾN ------------------ */
CREATE TABLE #lich
(
    MaTuyenCode VARCHAR(20),
    Gio         TIME(0),
    BienSo      VARCHAR(20),
    Gia         DECIMAL(18,0)
);

INSERT #lich (MaTuyenCode, Gio, BienSo, Gia) VALUES
 -- Sài Gòn – Đà Lạt (318 km)
 ('SGN-DLT', '06:00', '51B-123.45', 290000),
 ('SGN-DLT', '08:00', '49B-111.22', 300000),
 ('SGN-DLT', '10:00', '51B-678.90', 420000),
 ('SGN-DLT', '13:00', '51B-123.45', 290000),
 ('SGN-DLT', '16:00', '49B-111.22', 300000),
 ('SGN-DLT', '20:00', '51B-123.45', 310000),
 ('SGN-DLT', '22:00', '51B-678.90', 420000),
 ('SGN-DLT', '23:00', '65B-333.44', 290000),
 -- Sài Gòn – Nha Trang (408 km)
 ('SGN-NTR', '07:00', '49B-111.22', 350000),
 ('SGN-NTR', '09:00', '29B-100.02', 480000),
 ('SGN-NTR', '20:00', '49B-111.22', 360000),
 ('SGN-NTR', '22:00', '29B-100.02', 480000),
 ('SGN-NTR', '23:30', '51B-123.45', 350000),
 -- Sài Gòn – Vũng Tàu (122 km, chạy dày)
 ('SGN-VTU', '06:00', '51B-678.90', 180000),
 ('SGN-VTU', '08:00', '15B-300.01', 250000),
 ('SGN-VTU', '10:00', '51B-678.90', 180000),
 ('SGN-VTU', '13:00', '15B-300.01', 250000),
 ('SGN-VTU', '15:00', '51B-678.90', 180000),
 ('SGN-VTU', '17:00', '29B-400.01', 260000),
 ('SGN-VTU', '18:30', '15B-300.02', 160000),
 -- Sài Gòn – Cần Thơ (170 km)
 ('SGN-CTH', '06:00', '65B-333.44', 220000),
 ('SGN-CTH', '09:00', '47B-200.01', 230000),
 ('SGN-CTH', '14:00', '65B-333.44', 220000),
 ('SGN-CTH', '20:00', '47B-200.01', 240000),
 -- Đà Lạt – Nha Trang (140 km)
 ('DLT-NTR', '07:30', '65B-333.44', 200000),
 ('DLT-NTR', '13:00', '47B-200.02', 210000),
 -- Hà Nội – Sa Pa (340 km)
 ('HAN-SPA', '07:00', '29B-100.01', 350000),
 ('HAN-SPA', '22:00', '29B-100.03', 300000),
 ('HAN-SPA', '23:00', '29B-100.01', 380000),
 ('HAN-SPA', '23:30', '29B-400.02', 360000),
 -- Sài Gòn – Buôn Ma Thuột (354 km)
 ('SGN-BMT', '07:00', '47B-200.02', 320000),
 ('SGN-BMT', '20:00', '47B-200.01', 330000),
 ('SGN-BMT', '22:00', '47B-200.03', 520000),
 ('SGN-BMT', '23:00', '47B-200.02', 320000),
 -- Hà Nội – Hải Phòng (83 km, chạy dày)
 ('HAN-HPH', '06:00', '15B-300.02', 150000),
 ('HAN-HPH', '08:00', '15B-300.01', 200000),
 ('HAN-HPH', '10:00', '29B-100.03', 140000),
 ('HAN-HPH', '14:00', '15B-300.02', 150000),
 ('HAN-HPH', '16:00', '15B-300.01', 200000),
 ('HAN-HPH', '18:00', '29B-100.03', 140000),
 ('HAN-HPH', '19:30', '15B-300.03', 160000);
GO

/* ------------------------- 7. SINH CHUYẾN 21 NGÀY ---------------------- */
DECLARE @batDau DATE = CAST(GETDATE() AS DATE);
DECLARE @soNgay INT  = 21;

;WITH ngay AS (
    SELECT TOP (@soNgay) DATEADD(DAY, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1, @batDau) AS Ngay
    FROM sys.all_objects
)
INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT t.MaTuyen,
       x.MaXe,
       n.Ngay,
       l.Gio,
       DATEADD(MINUTE, t.ThoiGianPhut,
               DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), l.Gio), CAST(n.Ngay AS DATETIME2(0)))),
       l.Gia,
       1
FROM #lich AS l
JOIN dbo.TuyenXe AS t ON t.MaCode = l.MaTuyenCode
JOIN dbo.Xe AS x      ON x.BienSo = l.BienSo
CROSS JOIN ngay AS n
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.ChuyenXe AS c
    WHERE c.MaTuyen = t.MaTuyen
      AND c.NgayDi = n.Ngay
      AND c.GioKhoiHanh = l.Gio
);
GO

DROP TABLE IF EXISTS #lich;
GO
DROP TABLE IF EXISTS #xe;
GO

/* --------------------------- 8. KIỂM TRA ------------------------------- */
SELECT COUNT(*) AS TongChuyen,
       MIN(NgayDi) AS TuNgay,
       MAX(NgayDi) AS DenNgay,
       (SELECT COUNT(*) FROM dbo.ChuyenXe_Ghe) AS TongGhe
FROM dbo.ChuyenXe;

SELECT t.MaCode, t.TenTuyen, COUNT(c.MaChuyen) AS SoChuyen
FROM dbo.TuyenXe AS t
LEFT JOIN dbo.ChuyenXe AS c ON c.MaTuyen = t.MaTuyen
GROUP BY t.MaCode, t.TenTuyen
ORDER BY SoChuyen DESC;
GO

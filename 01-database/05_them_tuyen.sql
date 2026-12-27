/* =============================================================================
   05_them_tuyen.sql — Mở rộng mạng tuyến theo dữ liệu công khai của Vexere
   -----------------------------------------------------------------------------
   Nguồn tham chiếu giá: trang chủ vexere.com (mục "Tuyến đường phổ biến"):
       Hà Nội - Sa Pa      từ 250.000đ   (đã có trong seed cũ)
       Hà Nội - Hải Phòng  từ 130.000đ   (đã có trong seed cũ)
       Sài Gòn - Đà Lạt    từ 189.000đ   (đã có trong seed cũ)
       Sài Gòn - Nha Trang từ 200.000đ   (đã có trong seed cũ)
   Các tuyến mới dưới đây là hành lang liên tỉnh có thật; khoảng cách/thời gian
   là số liệu địa lý phổ thông, giá niêm yết lấy theo mặt bằng của 4 tuyến trên.

   Nguyên tắc:
   - Chỉ thêm bến / tuyến / chuyến. KHÔNG thêm nhà xe mới để không phải gán
     điểm đánh giá giả cho thương hiệu thật.
   - Dùng lại Xe sẵn có (mỗi xe chạy được nhiều tuyến).
   - Ghế của từng chuyến do trigger TR_ChuyenXe_SinhGhe tự sinh.
   - Chạy lại nhiều lần không nhân đôi dữ liệu (NOT EXISTS ở cả 3 bước).
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
/* Bảng có filtered index / computed column yêu cầu 2 option này khi INSERT */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ------------------------------------------------------------------ 1. BẾN XE */
INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi)
SELECT v.MaCode, v.TenBen, v.TinhThanh, v.DiaChi
FROM (VALUES
    ('DAD', N'Bến xe Đà Nẵng',      N'Đà Nẵng',        N'201 Tôn Đức Thắng, Liên Chiểu'),
    ('HUE', N'Bến xe Phía Nam Huế', N'Huế',            N'08 Hồ Đắc Di, An Cựu'),
    ('PTH', N'Bến xe Phan Thiết',   N'Bình Thuận',     N'01 Võ Văn Kiệt, Phan Thiết'),
    ('UIH', N'Bến xe Quy Nhơn',     N'Bình Định',      N'71 Tây Sơn, Quy Nhơn'),
    ('VII', N'Bến xe Vinh',         N'Nghệ An',        N'01 Lê Nin, TP. Vinh'),
    ('THO', N'Bến xe Thanh Hóa',    N'Thanh Hóa',      N'Đại lộ Lê Lợi, TP. Thanh Hóa'),
    ('HLG', N'Bến xe Bãi Cháy',     N'Quảng Ninh',     N'Bãi Cháy, TP. Hạ Long'),
    ('NBI', N'Bến xe Ninh Bình',    N'Ninh Bình',      N'01 Trần Hưng Đạo, TP. Ninh Bình'),
    ('RAG', N'Bến xe Rạch Giá',     N'Kiên Giang',     N'01 Nguyễn Trung Trực, Rạch Giá'),
    ('TNI', N'Bến xe Tây Ninh',     N'Tây Ninh',       N'01 Trưng Nữ Vương, TP. Tây Ninh')
) AS v(MaCode, TenBen, TinhThanh, DiaChi)
WHERE NOT EXISTS (SELECT 1 FROM dbo.BenXe AS b WHERE b.MaCode = v.MaCode);
GO

/* ------------------------------------------------------------------ 2. TUYẾN XE */
INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut, TrangThai)
SELECT v.MaCode, v.TenTuyen, bd.MaBen, bn.MaBen, v.Km, v.Phut, 1
FROM (VALUES
    ('SGN-DAD', N'Sài Gòn - Đà Nẵng',    'SGN', 'DAD', 960, 1080),
    ('SGN-PTH', N'Sài Gòn - Phan Thiết', 'SGN', 'PTH', 200,  240),
    ('SGN-UIH', N'Sài Gòn - Quy Nhơn',   'SGN', 'UIH', 670,  780),
    ('SGN-RAG', N'Sài Gòn - Rạch Giá',   'SGN', 'RAG', 250,  330),
    ('SGN-TNI', N'Sài Gòn - Tây Ninh',   'SGN', 'TNI', 100,  120),
    ('HAN-DAD', N'Hà Nội - Đà Nẵng',     'HAN', 'DAD', 770,  900),
    ('HAN-VII', N'Hà Nội - Vinh',        'HAN', 'VII', 300,  330),
    ('HAN-THO', N'Hà Nội - Thanh Hóa',   'HAN', 'THO', 160,  210),
    ('HAN-HLG', N'Hà Nội - Hạ Long',     'HAN', 'HLG', 160,  180),
    ('HAN-NBI', N'Hà Nội - Ninh Bình',   'HAN', 'NBI', 100,  120),
    ('DAD-HUE', N'Đà Nẵng - Huế',        'DAD', 'HUE', 110,  150)
) AS v(MaCode, TenTuyen, MaDi, MaDen, Km, Phut)
JOIN dbo.BenXe AS bd ON bd.MaCode = v.MaDi
JOIN dbo.BenXe AS bn ON bn.MaCode = v.MaDen
WHERE NOT EXISTS (SELECT 1 FROM dbo.TuyenXe AS t WHERE t.MaCode = v.MaCode);
GO

/* ------------------------------------------------------------------ 3. CHUYẾN XE
   Mỗi dòng = một khung giờ cố định chạy hằng ngày trong @soNgay ngày tới.
   MaXe chọn theo loại tuyến: đường dài -> giường nằm, ngắn -> limousine/ghế ngồi.
   -------------------------------------------------------------------------- */
DECLARE @batDau DATE = CAST(GETDATE() AS DATE);
DECLARE @soNgay INT  = 21;

IF OBJECT_ID('tempdb..#lich') IS NOT NULL DROP TABLE #lich;
CREATE TABLE #lich (TuyenCode VARCHAR(12), MaXe INT, Gio TIME, Gia DECIMAL(18,0));

INSERT #lich (TuyenCode, MaXe, Gio, Gia) VALUES
    -- Sài Gòn -> Đà Nẵng (18h): giường nằm
    ('SGN-DAD',  1, '06:00', 550000),
    ('SGN-DAD', 15, '19:00', 520000),
    -- Sài Gòn -> Phan Thiết (4h)
    ('SGN-PTH',  2, '07:30', 190000),
    ('SGN-PTH',  3, '13:00', 170000),
    -- Sài Gòn -> Quy Nhơn (13h)
    ('SGN-UIH',  1, '18:00', 450000),
    -- Sài Gòn -> Rạch Giá (5h30)
    ('SGN-RAG',  4, '08:00', 250000),
    ('SGN-RAG', 12, '15:00', 220000),
    -- Sài Gòn -> Tây Ninh (2h)
    ('SGN-TNI',  6, '06:30', 110000),
    ('SGN-TNI',  6, '16:30', 110000),
    -- Hà Nội -> Đà Nẵng (15h)
    ('HAN-DAD',  5, '18:00', 450000),
    ('HAN-DAD', 15, '08:00', 480000),
    -- Hà Nội -> Vinh (5h30)
    ('HAN-VII',  8, '07:00', 280000),
    ('HAN-VII', 13, '21:00', 260000),
    -- Hà Nội -> Thanh Hóa (3h30)
    ('HAN-THO',  7, '06:00', 150000),
    ('HAN-THO',  7, '15:00', 150000),
    -- Hà Nội -> Hạ Long (3h)
    ('HAN-HLG', 11, '07:00', 200000),
    ('HAN-HLG', 11, '17:00', 200000),
    -- Hà Nội -> Ninh Bình (2h)
    ('HAN-NBI',  6, '08:00', 120000),
    ('HAN-NBI',  6, '13:00', 120000),
    -- Đà Nẵng -> Huế (2h30)
    ('DAD-HUE',  2, '07:00', 120000),
    ('DAD-HUE',  2, '13:00', 120000),
    ('DAD-HUE',  2, '17:00', 120000);

/* Không đặt GO ở đây: @soNgay là biến batch, qua GO sẽ mất. */
;WITH ngay AS (
    SELECT TOP (@soNgay) DATEADD(DAY, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1, @batDau) AS Ngay
    FROM sys.all_objects
)
INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT t.MaTuyen,
       l.MaXe,
       n.Ngay,
       l.Gio,
       DATEADD(MINUTE, t.ThoiGianPhut,
               DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), l.Gio),
                       CAST(n.Ngay AS DATETIME2(0)))),
       l.Gia,
       1
FROM #lich AS l
JOIN dbo.TuyenXe AS t ON t.MaCode = l.TuyenCode
CROSS JOIN ngay AS n
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ChuyenXe AS c
    WHERE c.MaTuyen = t.MaTuyen
      AND c.NgayDi = n.Ngay
      AND c.GioKhoiHanh = l.Gio
      AND c.MaXe = l.MaXe
);
GO

DROP TABLE IF EXISTS #lich;
GO

/* ------------------------------------------------------------------ 4. KIỂM TRA */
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

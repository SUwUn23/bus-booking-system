/* =============================================================================
   06_tuyen_chieu_ve.sql — Sinh chiều ngược cho mọi tuyến chưa có chiều về
   -----------------------------------------------------------------------------
   Vì sao cần: bảng TuyenXe là CÓ HƯỚNG. "Sài Gòn - Đà Lạt" và "Đà Lạt - Sài Gòn"
   là hai dòng khác nhau. Trước file này mọi tuyến chỉ có một chiều nên tìm chiều
   về luôn ra 0 chuyến.

   Cách làm:
   1. Với mỗi tuyến chưa có chiều ngược -> tạo tuyến đảo (đảo bến đi/bến đến,
      đảo tên "A - B" thành "B - A", giữ nguyên km và số phút).
   2. Nhân bản lịch chạy: mỗi chuyến chiều đi (từ hôm nay trở đi) sinh một chuyến
      chiều về cùng ngày, cùng xe, cùng giá; giờ khởi hành đẩy lùi 90 phút để
      không trùng khít giờ với chiều đi.
   3. Ghế do trigger TR_ChuyenXe_SinhGhe tự sinh.

   Chạy lại nhiều lần không nhân đôi (NOT EXISTS ở cả 2 bước).
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ------------------------------------------- 1. TUYẾN CHIỀU NGƯỢC */
IF OBJECT_ID('tempdb..#tuyenMoi') IS NOT NULL DROP TABLE #tuyenMoi;

SELECT bn.MaCode + '-' + bd.MaCode AS MaCode,   -- mã ĐẢO: bến đến đứng trước
       SUBSTRING(t.TenTuyen, CHARINDEX(' - ', t.TenTuyen) + 3, 200)
           + ' - ' + LEFT(t.TenTuyen, CHARINDEX(' - ', t.TenTuyen) - 1) AS TenTuyen,
       t.MaBenDen AS MaBenDi,
       t.MaBenDi  AS MaBenDen,
       t.KhoangCachKm,
       t.ThoiGianPhut
INTO #tuyenMoi
FROM dbo.TuyenXe AS t
JOIN dbo.BenXe  AS bd ON bd.MaBen = t.MaBenDi
JOIN dbo.BenXe  AS bn ON bn.MaBen = t.MaBenDen
WHERE CHARINDEX(' - ', t.TenTuyen) > 0
  AND NOT EXISTS (
        SELECT 1 FROM dbo.TuyenXe AS r
        WHERE r.MaBenDi = t.MaBenDen AND r.MaBenDen = t.MaBenDi
  );

INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut, TrangThai)
SELECT m.MaCode, m.TenTuyen, m.MaBenDi, m.MaBenDen, m.KhoangCachKm, m.ThoiGianPhut, 1
FROM #tuyenMoi AS m
WHERE NOT EXISTS (SELECT 1 FROM dbo.TuyenXe AS t WHERE t.MaCode = m.MaCode);
GO

/* ------------------------------------------- 2. CHUYẾN CHIỀU NGƯỢC */
DECLARE @homNay DATE = CAST(GETDATE() AS DATE);

IF OBJECT_ID('tempdb..#nguon') IS NOT NULL DROP TABLE #nguon;

SELECT rev.MaTuyen,
       c.MaXe,
       DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
               CAST(c.NgayDi AS DATETIME2(0))) AS KhoiHanh,
       c.GiaVeCoBan,
       rev.ThoiGianPhut
INTO #nguon
FROM dbo.ChuyenXe AS c
JOIN dbo.TuyenXe AS f   ON f.MaTuyen = c.MaTuyen
JOIN dbo.TuyenXe AS rev ON rev.MaBenDi = f.MaBenDen AND rev.MaBenDen = f.MaBenDi
WHERE c.NgayDi >= @homNay
  /* CHỈ nhân bản từ chiều "gốc" (bến đi có mã nhỏ hơn bến đến).
     Nếu nhân bản cả 2 chiều thì mỗi lần chạy lại sẽ sinh thêm một lớp chuyến
     lệch 90 phút -> script không còn idempotent. */
  AND f.MaBenDi < f.MaBenDen;

INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT n.MaTuyen,
       n.MaXe,
       CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS DATE),
       CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS TIME),
       DATEADD(MINUTE, n.ThoiGianPhut, DATEADD(MINUTE, 90, n.KhoiHanh)),
       n.GiaVeCoBan,
       1
FROM #nguon AS n
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ChuyenXe AS x
    WHERE x.MaTuyen      = n.MaTuyen
      AND x.NgayDi       = CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS DATE)
      AND x.GioKhoiHanh  = CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS TIME)
      AND x.MaXe         = n.MaXe
);
GO

DROP TABLE IF EXISTS #tuyenMoi;
DROP TABLE IF EXISTS #nguon;
GO

/* ------------------------------------------- 3. KIỂM TRA */
-- Tuyến nào vẫn chưa có chiều về?
SELECT COUNT(*) AS TuyenThieuChieuVe
FROM dbo.TuyenXe AS t
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.TuyenXe AS r
    WHERE r.MaBenDi = t.MaBenDen AND r.MaBenDen = t.MaBenDi
);

-- Số chuyến mỗi chiều của vài tuyến tiêu biểu
SELECT f.MaCode AS ChieuDi, rev.MaCode AS ChieuVe,
       (SELECT COUNT(*) FROM dbo.ChuyenXe c WHERE c.MaTuyen = f.MaTuyen)   AS SoChuyenDi,
       (SELECT COUNT(*) FROM dbo.ChuyenXe c WHERE c.MaTuyen = rev.MaTuyen) AS SoChuyenVe
FROM dbo.TuyenXe AS f
JOIN dbo.TuyenXe AS rev ON rev.MaBenDi = f.MaBenDen AND rev.MaBenDen = f.MaBenDi
WHERE f.MaBenDi < f.MaBenDen
ORDER BY f.MaCode;
GO

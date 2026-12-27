/* =============================================================================
   11 — QUẢN TRỊ DANH MỤC: TUYẾN / NHÀ XE / XE / GIÁ

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 11_quan_tri_danh_muc.sql

   Nội dung:
     1. TuyenXe.GiaVeCoBan  — giá mặc định theo tuyến
     2. NhaXe.TinhThanh     — vùng hoạt động (lọc xe theo tuyến)
     3. Xe.VipMoiTang       — số ghế VIP mỗi tầng khi sinh sơ đồ
     4. CauHinh             — PhuThuVip (%), ThoiGianQuayDau (phút)
     5. Trigger sinh ghế áp phụ thu VIP
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

USE BusBooking;
GO

/* ------------------------- 1. Giá mặc định theo tuyến ------------------- */
IF COL_LENGTH('dbo.TuyenXe', 'GiaVeCoBan') IS NULL
    ALTER TABLE dbo.TuyenXe ADD GiaVeCoBan DECIMAL(18,0) NULL;
GO

/* Lấy giá của chuyến gần nhất làm giá mặc định */
UPDATE t
SET    t.GiaVeCoBan = x.Gia
FROM   dbo.TuyenXe AS t
CROSS APPLY (
    SELECT TOP 1 c.GiaVeCoBan AS Gia
    FROM   dbo.ChuyenXe AS c
    WHERE  c.MaTuyen = t.MaTuyen
    ORDER BY c.NgayDi DESC, c.MaChuyen DESC
) AS x
WHERE  t.GiaVeCoBan IS NULL;
GO

/* Tuyến chưa từng có chuyến: ước tính 1.000đ/km, tối thiểu 100.000đ */
UPDATE dbo.TuyenXe
SET    GiaVeCoBan = CASE
                        WHEN KhoangCachKm IS NOT NULL AND KhoangCachKm > 0
                            THEN CAST(ROUND(KhoangCachKm * 1000, -3) AS DECIMAL(18,0))
                        ELSE 200000
                    END
WHERE  GiaVeCoBan IS NULL;
GO

/* --------------------------- 2. Vùng nhà xe ---------------------------- */
IF COL_LENGTH('dbo.NhaXe', 'TinhThanh') IS NULL
    ALTER TABLE dbo.NhaXe ADD TinhThanh NVARCHAR(100) NULL;
GO

UPDATE dbo.NhaXe
SET    TinhThanh = CASE MaCode
                        WHEN 'PN'  THEN N'TP. Hồ Chí Minh'
                        WHEN 'HV'  THEN N'TP. Hồ Chí Minh'
                        WHEN 'CN'  THEN N'Lâm Đồng'
                        WHEN 'DB'  THEN N'Cần Thơ'
                        WHEN 'TL'  THEN N'Hà Nội'
                        WHEN 'TNG' THEN N'Đắk Lắk'
                        WHEN 'DBL' THEN N'Hải Phòng'
                        WHEN 'HHL' THEN N'Hà Nội'
                        ELSE TinhThanh
                    END
WHERE  TinhThanh IS NULL;
GO

/* ------------------------- 3. Số ghế VIP mỗi tầng ---------------------- */
IF COL_LENGTH('dbo.Xe', 'VipMoiTang') IS NULL
    ALTER TABLE dbo.Xe ADD VipMoiTang TINYINT NOT NULL
        CONSTRAINT DF_Xe_VipMoiTang DEFAULT (0);
GO

/* ------------------------------ 4. Cấu hình ---------------------------- */
IF OBJECT_ID(N'dbo.CauHinh', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CauHinh
    (
        Khoa   VARCHAR(50)  NOT NULL CONSTRAINT PK_CauHinh PRIMARY KEY,
        GiaTri NVARCHAR(200) NOT NULL,
        MoTa   NVARCHAR(255) NULL
    );
END;
GO

MERGE dbo.CauHinh AS t
USING (VALUES
    ('PhuThuVip',       '0',  N'Phụ thu ghế VIP (%) so với giá cơ bản'),
    ('ThoiGianQuayDau', '30', N'Thời gian quay đầu tối thiểu (phút) giữa hai chuyến của cùng xe')
) AS s (Khoa, GiaTri, MoTa)
ON t.Khoa = s.Khoa
WHEN NOT MATCHED THEN
    INSERT (Khoa, GiaTri, MoTa) VALUES (s.Khoa, s.GiaTri, s.MoTa);
GO

/* ------------------- 5. Trigger sinh ghế áp phụ thu VIP ---------------- */
CREATE OR ALTER TRIGGER dbo.TR_ChuyenXe_SinhGhe
ON dbo.ChuyenXe
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @phuThu DECIMAL(5,2) =
        ISNULL((SELECT TRY_CAST(GiaTri AS DECIMAL(5,2))
                FROM dbo.CauHinh WHERE Khoa = 'PhuThuVip'), 0);

    INSERT INTO dbo.ChuyenXe_Ghe (MaChuyen, MaGhe, GiaVe, TrangThai)
    SELECT  i.MaChuyen,
            g.MaGhe,
            CAST(i.GiaVeCoBan *
                 CASE WHEN g.LoaiGhe = 2 THEN 1 + @phuThu / 100.0 ELSE 1 END
                 AS DECIMAL(18,0)),
            0
    FROM inserted AS i
    JOIN dbo.Ghe AS g ON g.MaXe = i.MaXe;
END;
GO

PRINT N'=== 11: đã thêm giá tuyến, vùng nhà xe, phụ thu VIP, cấu hình ===';
GO

/* =============================================================================
   BỔ SUNG: bảng NHÀ XE (đơn vị vận hành)
   -----------------------------------------------------------------------------
   Trước đây chỉ có Xe (phương tiện). Thực tế khách chọn theo NHÀ XE
   (thương hiệu, đánh giá, ảnh xe) chứ không chọn theo biển số.
   Chạy sau 01_schema.sql và 02_seed.sql.
   ============================================================================= */
USE BusBooking;
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'dbo.NhaXe', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.NhaXe
    (
        MaNhaXe     INT IDENTITY(1,1) NOT NULL,
        MaCode      VARCHAR(20)       NOT NULL,      -- PN, HV, CN, DB
        TenNhaXe    NVARCHAR(100)     NOT NULL,
        MoTa        NVARCHAR(255)     NULL,
        MauLogo     VARCHAR(7)        NOT NULL CONSTRAINT DF_NhaXe_MauLogo DEFAULT ('#0f2c4d'),
        AnhUrl      VARCHAR(200)      NULL,          -- ảnh nội thất xe, /images/nhaxe/...
        DiemDanhGia DECIMAL(2,1)      NOT NULL CONSTRAINT DF_NhaXe_Diem DEFAULT (4.5),
        SoDanhGia   INT               NOT NULL CONSTRAINT DF_NhaXe_SoDanhGia DEFAULT (0),
        TrangThai   TINYINT           NOT NULL CONSTRAINT DF_NhaXe_TrangThai DEFAULT (1),

        CONSTRAINT PK_NhaXe PRIMARY KEY CLUSTERED (MaNhaXe),
        CONSTRAINT UQ_NhaXe_MaCode UNIQUE (MaCode),
        CONSTRAINT CK_NhaXe_Diem CHECK (DiemDanhGia BETWEEN 0 AND 5)
    );
END;
GO

IF COL_LENGTH('dbo.Xe', 'MaNhaXe') IS NULL
BEGIN
    ALTER TABLE dbo.Xe ADD MaNhaXe INT NULL;
    ALTER TABLE dbo.Xe ADD CONSTRAINT FK_Xe_NhaXe
        FOREIGN KEY (MaNhaXe) REFERENCES dbo.NhaXe (MaNhaXe);
END;
GO

/* ---------- Nhà xe mẫu (thương hiệu hư cấu, tránh dùng tên thật) ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe)
BEGIN
    INSERT INTO dbo.NhaXe (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia) VALUES
     (N'PN', N'Phương Nam Express',  N'Giường nằm cao cấp tuyến miền Tây và Đà Lạt',
      N'#C0392B', N'/images/nhaxe/phuong-nam-800.webp', 4.7, 3529),
     (N'HV', N'Hải Vân Limousine',   N'Limousine phòng đôi, đưa đón tận nơi',
      N'#1A5490', N'/images/nhaxe/hai-van-800.webp',    4.9, 2160),
     (N'CN', N'Cao Nguyên Travel',   N'Xe giường nằm 34 chỗ, chạy tuyến đèo',
      N'#0F766E', N'/images/nhaxe/cao-nguyen-800.webp', 4.5, 1284),
     (N'DB', N'Đồng Bằng Lines',     N'Xe 2 tầng, giá tiết kiệm',
      N'#B45309', N'/images/nhaxe/dong-bang-800.webp',  4.3, 876);
END;
GO

/* ---------- Gán nhà xe cho 4 xe hiện có ---------- */
UPDATE x SET x.MaNhaXe = n.MaNhaXe
FROM dbo.Xe AS x
JOIN dbo.NhaXe AS n
     ON n.MaCode = CASE x.BienSo
                       WHEN N'51B-123.45' THEN 'PN'
                       WHEN N'51B-678.90' THEN 'HV'
                       WHEN N'49B-111.22' THEN 'CN'
                       ELSE 'DB'
                   END
WHERE x.MaNhaXe IS NULL;
GO

SELECT n.MaCode, n.TenNhaXe, n.DiemDanhGia, COUNT(x.MaXe) AS SoXe
FROM dbo.NhaXe AS n
LEFT JOIN dbo.Xe AS x ON x.MaNhaXe = n.MaNhaXe
GROUP BY n.MaCode, n.TenNhaXe, n.DiemDanhGia
ORDER BY n.MaCode;
GO

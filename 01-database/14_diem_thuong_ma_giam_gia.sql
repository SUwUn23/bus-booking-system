/* =============================================================================
   14 — ĐIỂM THƯỞNG & MÃ GIẢM GIÁ

   - MaGiamGia : mã công khai / mã đổi điểm / mã cá nhân
   - DiemThuong: sổ điểm (+10 mỗi chuyến, -điểm khi đổi mã)
   - DatCho    : thêm MaGiamGia + SoTienGiam

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 14_diem_thuong_ma_giam_gia.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

/* ------------------------------ MÃ GIẢM GIÁ ---------------------------- */
IF OBJECT_ID(N'dbo.MaGiamGia', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaGiamGia
    (
        MaGiamGia    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaGiamGia PRIMARY KEY,
        MaCode       VARCHAR(30)       NOT NULL,
        Ten          NVARCHAR(150)     NOT NULL,
        MoTa         NVARCHAR(255)     NULL,
        Loai         TINYINT           NOT NULL,          -- 1: %, 2: số tiền
        GiaTri       DECIMAL(18,0)     NOT NULL,
        GiaTriToiDa  DECIMAL(18,0)     NULL,              -- trần giảm cho loại %
        DonToiThieu  DECIMAL(18,0)     NOT NULL CONSTRAINT DF_MaGiamGia_DonToiThieu DEFAULT (0),
        NgayBatDau   DATETIME2(0)      NULL,
        NgayKetThuc  DATETIME2(0)      NULL,
        SoLuong      INT               NULL,              -- NULL = không giới hạn
        DaDung       INT               NOT NULL CONSTRAINT DF_MaGiamGia_DaDung DEFAULT (0),
        MoiKhach     INT               NOT NULL CONSTRAINT DF_MaGiamGia_MoiKhach DEFAULT (1),
        DiemDoi      INT               NOT NULL CONSTRAINT DF_MaGiamGia_DiemDoi DEFAULT (0),
        MaKhachHang  INT               NULL,              -- NULL = công khai
        TrangThai    TINYINT           NOT NULL CONSTRAINT DF_MaGiamGia_TrangThai DEFAULT (1),
        NgayTao      DATETIME2(0)      NOT NULL CONSTRAINT DF_MaGiamGia_NgayTao DEFAULT (SYSDATETIME()),

        CONSTRAINT UQ_MaGiamGia_MaCode UNIQUE (MaCode),
        CONSTRAINT FK_MaGiamGia_KhachHang FOREIGN KEY (MaKhachHang)
            REFERENCES dbo.KhachHang (MaKhachHang),
        CONSTRAINT CK_MaGiamGia_Loai CHECK (Loai IN (1, 2)),
        CONSTRAINT CK_MaGiamGia_GiaTri CHECK (GiaTri > 0)
    );
END;
GO

/* ------------------------- ĐƠN HÀNG: GIẢM GIÁ -------------------------- */
IF COL_LENGTH('dbo.DatCho', 'MaGiamGia') IS NULL
    ALTER TABLE dbo.DatCho ADD MaGiamGia INT NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'SoTienGiam') IS NULL
    ALTER TABLE dbo.DatCho ADD SoTienGiam DECIMAL(18,0) NOT NULL
        CONSTRAINT DF_DatCho_SoTienGiam DEFAULT (0);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DatCho_MaGiamGia')
    ALTER TABLE dbo.DatCho ADD CONSTRAINT FK_DatCho_MaGiamGia
        FOREIGN KEY (MaGiamGia) REFERENCES dbo.MaGiamGia (MaGiamGia);
GO

/* ------------------------------ SỔ ĐIỂM -------------------------------- */
IF OBJECT_ID(N'dbo.DiemThuong', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiemThuong
    (
        MaDiem      BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DiemThuong PRIMARY KEY,
        MaKhachHang INT           NOT NULL,
        MaDatCho    INT           NULL,
        MaGiamGia   INT           NULL,
        SoDiem      INT           NOT NULL,             -- + cộng, - trừ
        Loai        TINYINT       NOT NULL,             -- 1: cộng chuyến, 2: đổi mã, 3: điều chỉnh
        MoTa        NVARCHAR(255) NULL,
        NgayTao     DATETIME2(0)  NOT NULL CONSTRAINT DF_DiemThuong_NgayTao DEFAULT (SYSDATETIME()),

        CONSTRAINT FK_DiemThuong_KhachHang FOREIGN KEY (MaKhachHang)
            REFERENCES dbo.KhachHang (MaKhachHang),
        CONSTRAINT FK_DiemThuong_DatCho FOREIGN KEY (MaDatCho)
            REFERENCES dbo.DatCho (MaDatCho),
        CONSTRAINT FK_DiemThuong_MaGiamGia FOREIGN KEY (MaGiamGia)
            REFERENCES dbo.MaGiamGia (MaGiamGia),
        CONSTRAINT CK_DiemThuong_Loai CHECK (Loai IN (1, 2, 3))
    );

    /* Mỗi đơn chỉ được cộng điểm một lần */
    CREATE UNIQUE INDEX UX_DiemThuong_CongChuyen
        ON dbo.DiemThuong (MaDatCho)
        WHERE Loai = 1 AND MaDatCho IS NOT NULL;
END;
GO

/* --------------------------- MÃ MẪU ------------------------------- */
MERGE dbo.MaGiamGia AS t
USING (VALUES
    ('WELCOME20', N'Giảm 20.000đ cho khách mới', N'Đơn từ 100.000đ', 2, 20000, NULL, 100000, NULL, NULL, NULL, 1, 0, 1),
    ('SGN50',     N'Giảm 50.000đ tuyến Sài Gòn',  N'Đơn từ 300.000đ', 2, 50000, NULL, 300000, NULL, NULL, NULL, 1, 0, 1),
    ('VIP10',     N'Giảm 10% tối đa 50.000đ',     N'Đơn từ 200.000đ', 1, 10,    50000, 200000, NULL, NULL, NULL, 1, 0, 1),
    ('CUOITUAN15',N'Cuối tuần giảm 15%',           N'Đơn từ 250.000đ', 1, 15,    60000, 250000, NULL, NULL, NULL, 1, 0, 1),
    ('DIEM100',   N'Đổi 100 điểm — giảm 30.000đ', N'Đơn từ 150.000đ', 2, 30000, NULL, 150000, NULL, NULL, NULL, 1, 100, 1),
    ('DIEM200',   N'Đổi 200 điểm — giảm 70.000đ', N'Đơn từ 300.000đ', 2, 70000, NULL, 300000, NULL, NULL, NULL, 1, 200, 1)
) AS s (MaCode, Ten, MoTa, Loai, GiaTri, GiaTriToiDa, DonToiThieu,
        NgayBatDau, NgayKetThuc, SoLuong, MoiKhach, DiemDoi, TrangThai)
ON t.MaCode = s.MaCode
WHEN NOT MATCHED THEN
    INSERT (MaCode, Ten, MoTa, Loai, GiaTri, GiaTriToiDa, DonToiThieu,
            NgayBatDau, NgayKetThuc, SoLuong, MoiKhach, DiemDoi, TrangThai)
    VALUES (s.MaCode, s.Ten, s.MoTa, s.Loai, s.GiaTri, s.GiaTriToiDa, s.DonToiThieu,
            s.NgayBatDau, s.NgayKetThuc, s.SoLuong, s.MoiKhach, s.DiemDoi, s.TrangThai);
GO

SELECT MaCode, Ten, Loai, GiaTri, DiemDoi, MaKhachHang, TrangThai
FROM dbo.MaGiamGia ORDER BY MaGiamGia;
GO

PRINT N'=== 14: đã thêm điểm thưởng & mã giảm giá ===';
GO

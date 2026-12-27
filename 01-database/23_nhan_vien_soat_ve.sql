/* =============================================================================
   23 - PHÂN QUYỀN "NHÂN VIÊN SOÁT VÉ"
   -----------------------------------------------------------------------------
   Trước đây chỉ có một role Admin (tài khoản cấu hình trong appsettings) làm được
   mọi việc: hủy đơn, hoàn tiền, đổi giá, xuất dữ liệu khách... và cả soát vé.

   Nay tách thêm role SoatVe:
       - Tài khoản trong bảng dbo.NhanVien (không phải tài khoản khách).
       - CHỈ vào được /soat-ve và các thao tác soát vé / thu tiền mặt.
       - KHÔNG vào được /admin (danh mục, giá, đơn hàng, báo cáo, hoàn tiền).

   Role vẫn đi trên cùng một cookie đăng nhập, phân quyền bằng
   [Authorize(Roles = "SoatVe,Admin")].

   Chạy:  sqlcmd -S . -E -I -d BusBooking -i 23_nhan_vien_soat_ve.sql
   ============================================================================= */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

IF OBJECT_ID('dbo.NhanVien', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.NhanVien
    (
        MaNhanVien      INT IDENTITY(1,1) NOT NULL,
        TenDangNhap     VARCHAR(50)       NOT NULL,   -- không dấu, không khoảng trắng
        HoTen           NVARCHAR(100)     NOT NULL,
        SoDienThoai     VARCHAR(11)       NULL,
        MatKhauHash     VARCHAR(200)      NOT NULL,   -- PBKDF2 "{vòng}.{salt}.{hash}"
        TrangThai       BIT               NOT NULL CONSTRAINT DF_NhanVien_TrangThai DEFAULT (1),

        /* Khóa tạm sau nhiều lần sai — cùng cơ chế với tài khoản khách */
        SoLanSai        INT               NOT NULL CONSTRAINT DF_NhanVien_SoLanSai DEFAULT (0),
        KhoaDen         DATETIME2(0)      NULL,

        NgayTao         DATETIME2(0)      NOT NULL CONSTRAINT DF_NhanVien_NgayTao DEFAULT (SYSDATETIME()),
        LanDangNhapCuoi DATETIME2(0)      NULL,

        CONSTRAINT PK_NhanVien PRIMARY KEY CLUSTERED (MaNhanVien),
        CONSTRAINT UQ_NhanVien_TenDangNhap UNIQUE (TenDangNhap),
        CONSTRAINT CK_NhanVien_TenDangNhap CHECK (TenDangNhap NOT LIKE '%[^a-zA-Z0-9._-]%')
    );

    CREATE INDEX IX_NhanVien_TrangThai ON dbo.NhanVien (TrangThai);
    PRINT N'  + Đã tạo bảng NhanVien';
END
ELSE
    PRINT N'  = NhanVien đã tồn tại, bỏ qua.';
GO

PRINT N'23_nhan_vien_soat_ve.sql: xong.';
GO

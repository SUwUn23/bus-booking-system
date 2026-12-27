/* =============================================================================
   19 — BỔ SUNG BẢO MẬT: KHÓA ĐĂNG NHẬP THEO TÀI KHOẢN

   - KhachHang.SoLanSai : số lần sai liên tiếp
   - KhachHang.KhoaDen  : khóa tạm đến thời điểm này

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 19_bao_mat_2.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

IF COL_LENGTH('dbo.KhachHang', 'SoLanSai') IS NULL
    ALTER TABLE dbo.KhachHang ADD SoLanSai INT NOT NULL
        CONSTRAINT DF_KhachHang_SoLanSai DEFAULT (0);
GO

IF COL_LENGTH('dbo.KhachHang', 'KhoaDen') IS NULL
    ALTER TABLE dbo.KhachHang ADD KhoaDen DATETIME2(0) NULL;
GO

PRINT N'=== 19: đã thêm khóa đăng nhập theo tài khoản ===';
GO

/* =============================================================================
   18 — ẢNH ĐẠI DIỆN KHÁCH HÀNG
   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 18_avatar.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

IF COL_LENGTH('dbo.KhachHang', 'AnhDaiDien') IS NULL
    ALTER TABLE dbo.KhachHang ADD AnhDaiDien VARCHAR(255) NULL;
GO

PRINT N'=== 18: đã thêm cột ảnh đại diện ===';
GO

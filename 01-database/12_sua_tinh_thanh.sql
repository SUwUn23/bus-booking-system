/* =============================================================================
   12 — SỬA DỮ LIỆU TỈNH/THÀNH BỊ MÓ HIỂU UNICODE

   Bản 11 chạy qua sqlcmd không bật UTF-8 nên các literal tiếng Việt trong
   UPDATE NhaXe.TinhThanh bị lưu thành mojibake ("TP. Há»“ ChÃ­ Minh").
   Script này ghi lại bằng NCHAR() — không phụ thuộc codepage của file/sqlcmd.

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 12_sua_tinh_thanh.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

/* TP. Hồ Chí Minh  (ồ = U+1ED3, í = U+00ED) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'TP. H' + NCHAR(7891) + N' Ch' + NCHAR(237) + N' Minh'
WHERE  MaCode IN ('PN', 'HV');
GO

/* Lâm Đồng  (â = U+00E2, Đ = U+0110, ồ = U+1ED3) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'L' + NCHAR(226) + N'm ' + NCHAR(272) + NCHAR(7891) + N'ng'
WHERE  MaCode = 'CN';
GO

/* Cần Thơ  (ầ = U+1EA7, ơ = U+01A1) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'C' + NCHAR(7847) + N'n Th' + NCHAR(417)
WHERE  MaCode = 'DB';
GO

/* Hà Nội  (à = U+00E0, ộ = U+1ED9) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'H' + NCHAR(224) + N' N' + NCHAR(7897) + N'i'
WHERE  MaCode IN ('TL', 'HHL');
GO

/* Đắk Lắk  (Đ = U+0110, ắ = U+1EAF) */
UPDATE dbo.NhaXe
SET    TinhThanh = NCHAR(272) + NCHAR(7855) + N'k L' + NCHAR(7855) + N'k'
WHERE  MaCode = 'TNG';
GO

/* Hải Phòng  (ả = U+1EA3, ò = U+00F2) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'H' + NCHAR(7843) + N'i Ph' + NCHAR(242) + N'ng'
WHERE  MaCode = 'DBL';
GO

SELECT MaCode, TenNhaXe, TinhThanh, LEN(TinhThanh) AS DoDai
FROM   dbo.NhaXe
ORDER BY MaNhaXe;
GO

PRINT N'=== 12: đã sửa tỉnh/thành nhà xe ===';
GO

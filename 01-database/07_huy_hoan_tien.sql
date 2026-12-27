SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* =============================================================================
   07_huy_hoan_tien.sql — Hủy đơn & hoàn tiền
   -----------------------------------------------------------------------------
   Thêm 3 cột vào dbo.DatCho để lưu vết khi khách hủy đơn:
     SoTienHoan  : số tiền thực hoàn (0 nếu hủy sát giờ, NULL nếu chưa hủy)
     NgayHuy     : thời điểm khách bấm hủy
     LyDoHuy     : lý do khách chọn (không bắt buộc)

   Trạng thái hoàn tiền của giao dịch dùng sẵn ThanhToan.TrangThai = 3
   (đã được định nghĩa trong 01_schema.sql: 0 khởi tạo, 1 thành công,
   2 thất bại, 3 hoàn tiền) nên KHÔNG cần bảng mới.

   Chạy lại nhiều lần không lỗi (mỗi cột kiểm tra COL_LENGTH trước khi thêm).
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH('dbo.DatCho', 'SoTienHoan') IS NULL
    ALTER TABLE dbo.DatCho ADD SoTienHoan DECIMAL(18,0) NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'NgayHuy') IS NULL
    ALTER TABLE dbo.DatCho ADD NgayHuy DATETIME2(0) NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'LyDoHuy') IS NULL
    ALTER TABLE dbo.DatCho ADD LyDoHuy NVARCHAR(200) NULL;
GO

/* Số tiền hoàn không được âm và không vượt quá tổng tiền đơn */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_DatCho_SoTienHoan')
    ALTER TABLE dbo.DatCho ADD CONSTRAINT CK_DatCho_SoTienHoan
        CHECK (SoTienHoan IS NULL OR (SoTienHoan >= 0 AND SoTienHoan <= TongTien));
GO

/* Tra cứu nhanh đơn đã hủy / đã hoàn tiền */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DatCho_NgayHuy')
    CREATE INDEX IX_DatCho_NgayHuy ON dbo.DatCho (NgayHuy)
        INCLUDE (MaKhachHang, SoTienHoan) WHERE NgayHuy IS NOT NULL;
GO

PRINT N'07_huy_hoan_tien.sql: xong.';
GO

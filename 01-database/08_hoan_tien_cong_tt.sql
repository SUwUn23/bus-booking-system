SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* =============================================================================
   08_hoan_tien_cong_tt.sql — Vết hoàn tiền phía cổng thanh toán
   -----------------------------------------------------------------------------
   Khi hủy đơn đã thanh toán, ngoài việc đánh dấu DatCho.SoTienHoan, ta còn
   phải gọi API hoàn tiền của VNPay. Cần lưu lại mã giao dịch hoàn tiền do
   cổng trả về để đối soát và tránh hoàn hai lần.

   Thêm vào dbo.ThanhToan:
     SoTienHoan     : số tiền đã hoàn qua cổng (NULL = chưa hoàn)
     MaGiaoDichHoan : mã giao dịch hoàn tiền do cổng sinh
     ThoiGianHoan   : thời điểm cổng xác nhận hoàn
     MaPhanHoiHoan  : mã phản hồi của cổng cho lệnh hoàn (00 = thành công)

   Chạy lại nhiều lần không lỗi.
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH('dbo.ThanhToan', 'SoTienHoan') IS NULL
    ALTER TABLE dbo.ThanhToan ADD SoTienHoan DECIMAL(18,0) NULL;
GO

IF COL_LENGTH('dbo.ThanhToan', 'MaGiaoDichHoan') IS NULL
    ALTER TABLE dbo.ThanhToan ADD MaGiaoDichHoan VARCHAR(50) NULL;
GO

IF COL_LENGTH('dbo.ThanhToan', 'ThoiGianHoan') IS NULL
    ALTER TABLE dbo.ThanhToan ADD ThoiGianHoan DATETIME2(0) NULL;
GO

IF COL_LENGTH('dbo.ThanhToan', 'MaPhanHoiHoan') IS NULL
    ALTER TABLE dbo.ThanhToan ADD MaPhanHoiHoan VARCHAR(10) NULL;
GO

/* Một giao dịch gốc chỉ được hoàn một lần -> chặn hoàn trùng ở tầng CSDL */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_ThanhToan_MaGiaoDichHoan')
    CREATE UNIQUE INDEX UX_ThanhToan_MaGiaoDichHoan
        ON dbo.ThanhToan (MaGiaoDichHoan)
        WHERE MaGiaoDichHoan IS NOT NULL;
GO

PRINT N'08_hoan_tien_cong_tt.sql: xong.';
GO

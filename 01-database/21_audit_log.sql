/* =============================================================================
   21 - NHẬT KÝ THAO TÁC QUẢN TRỊ (AuditLog)
   -----------------------------------------------------------------------------
   Ghi lại ai đã hủy đơn / hoàn tiền / hủy chuyến / đổi giá / xuất dữ liệu khách.
   Không có bảng này thì khi khách hỏi "ai hoàn tiền đơn của tôi" sẽ không có
   câu trả lời nào.

   Chạy:  sqlcmd -S . -E -I -d BusBooking -i 21_audit_log.sql
   ============================================================================= */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

IF OBJECT_ID('dbo.AuditLog', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AuditLog
    (
        MaAuditLog     BIGINT IDENTITY(1,1) NOT NULL,
        NguoiThucHien  NVARCHAR(100)   NOT NULL,
        VaiTro         VARCHAR(20)     NOT NULL,
        HanhDong       VARCHAR(40)     NOT NULL,
        DoiTuong       VARCHAR(60)     NOT NULL,
        ChiTiet        NVARCHAR(1000)  NULL,
        DiaChiIp       VARCHAR(45)     NULL,
        ThoiGian       DATETIME2(0)    NOT NULL CONSTRAINT DF_AuditLog_ThoiGian DEFAULT (SYSDATETIME()),

        CONSTRAINT PK_AuditLog PRIMARY KEY CLUSTERED (MaAuditLog)
    );

    -- Truy vấn thường gặp: "đơn này bị ai hủy" và "hôm nay admin làm gì"
    CREATE INDEX IX_AuditLog_DoiTuong ON dbo.AuditLog (DoiTuong, ThoiGian DESC);
    CREATE INDEX IX_AuditLog_ThoiGian ON dbo.AuditLog (ThoiGian DESC);

    PRINT N'  + Đã tạo bảng AuditLog';
END
ELSE
    PRINT N'  = AuditLog đã tồn tại, bỏ qua.';
GO

PRINT N'21_audit_log.sql: xong.';
GO

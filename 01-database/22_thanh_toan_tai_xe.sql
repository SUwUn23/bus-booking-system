/* =============================================================================
   22 - THANH TOÁN KHI LÊN XE (thu tiền mặt tại xe)
   -----------------------------------------------------------------------------
   Đề bài cho phép chọn "thanh toán trực tuyến HOẶC thanh toán khi lên xe".

   Nguyên tắc: đơn thu tại xe KHÔNG dùng chung trạng thái "chờ thanh toán",
   vì job sp_NhaGheHetHan sẽ hủy mọi đơn TrangThai = 0 quá 10 phút.

       TrangThai  Ý nghĩa                     Ghế        Hết hạn tự động?
       ---------  ---------------------------  ---------  ------------------
       0          Chờ thanh toán (online)     đang giữ   Có, sau 10 phút
       1          Đã thanh toán                đã bán     Không
       2          Đã hủy                       nhả        —
       3          Hết hạn giữ chỗ              nhả        —
       4          Đã đặt – thu tại xe (MỚI)    đã bán     Không
       5          Không đến (MỚI)              —          —

   Vé của đơn 4 vẫn có TrangThai = 1 (vé hợp lệ để lên xe); tiền chỉ được ghi
   nhận khi nhân viên bấm "Đã thu tiền", lúc đó mới sinh dòng ThanhToan.

   Chạy:  sqlcmd -S . -E -I -d BusBooking -i 22_thanh_toan_tai_xe.sql
   ============================================================================= */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

/* ---- 1. DatCho: phương thức thanh toán + dấu vết thu tiền ----------------- */
IF COL_LENGTH('dbo.DatCho', 'PhuongThucThanhToan') IS NULL
BEGIN
    ALTER TABLE dbo.DatCho
        ADD PhuongThucThanhToan TINYINT NOT NULL
            CONSTRAINT DF_DatCho_PhuongThuc DEFAULT (1);   -- 1: online, 2: tại xe
    PRINT N'  + DatCho.PhuongThucThanhToan';
END
GO

IF COL_LENGTH('dbo.DatCho', 'NgayThuTien') IS NULL
BEGIN
    ALTER TABLE dbo.DatCho ADD NgayThuTien DATETIME2(0) NULL;
    PRINT N'  + DatCho.NgayThuTien';
END
GO

IF COL_LENGTH('dbo.DatCho', 'NguoiThuTien') IS NULL
BEGIN
    ALTER TABLE dbo.DatCho ADD NguoiThuTien NVARCHAR(100) NULL;
    PRINT N'  + DatCho.NguoiThuTien';
END
GO

IF COL_LENGTH('dbo.DatCho', 'KhongDen') IS NULL
BEGIN
    ALTER TABLE dbo.DatCho
        ADD KhongDen BIT NOT NULL CONSTRAINT DF_DatCho_KhongDen DEFAULT (0);
    PRINT N'  + DatCho.KhongDen';
END
GO

/* ---- 2. Khách hàng: đếm số lần không đến ---------------------------------- */
IF COL_LENGTH('dbo.KhachHang', 'SoLanKhongDen') IS NULL
BEGIN
    ALTER TABLE dbo.KhachHang
        ADD SoLanKhongDen INT NOT NULL CONSTRAINT DF_KhachHang_KhongDen DEFAULT (0);
    PRINT N'  + KhachHang.SoLanKhongDen';
END
GO

/* ---- 3. Chỉ mục phục vụ báo cáo tiền mặt ---------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_DatCho_ThuTaiXe' AND object_id = OBJECT_ID('dbo.DatCho'))
BEGIN
    CREATE INDEX IX_DatCho_ThuTaiXe
        ON dbo.DatCho (PhuongThucThanhToan, TrangThai, MaChuyen)
        WHERE PhuongThucThanhToan = 2;
    PRINT N'  + IX_DatCho_ThuTaiXe';
END
GO

/* ---- 4. Chặn trạng thái lạ ------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = 'CK_DatCho_TrangThai' AND parent_object_id = OBJECT_ID('dbo.DatCho'))
BEGIN
    ALTER TABLE dbo.DatCho WITH NOCHECK
        ADD CONSTRAINT CK_DatCho_TrangThai CHECK (TrangThai BETWEEN 0 AND 5);
END
GO

/* ---- 5. Đơn thu tại xe phải có phương thức = 2 ---------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = 'CK_DatCho_ThuTaiXe' AND parent_object_id = OBJECT_ID('dbo.DatCho'))
BEGIN
    ALTER TABLE dbo.DatCho WITH NOCHECK
        ADD CONSTRAINT CK_DatCho_ThuTaiXe
            CHECK (TrangThai NOT IN (4, 5) OR PhuongThucThanhToan = 2);
END
GO

PRINT N'22_thanh_toan_tai_xe.sql: xong.';
GO

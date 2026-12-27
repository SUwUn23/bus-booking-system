/* =============================================================================
   10 — SỬA LỖI NGHIỆP VỤ PHÁT HIỆN KHI RÀ SOÁT BẢO MẬT

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -i 10_bao_mat_nghiep_vu.sql

   Gồm 2 thay đổi:
     1. TR_Ve_DongBoTrangThaiGhe: xóa MaDatChoGiu khi ghế không còn vé sống.
     2. TR_ThanhToan_CapNhatDonHang: không phục hồi đơn đã hủy/hết hạn.
   ============================================================================= */
/* BẮT BUỘC: trigger trên bảng có filtered index (Ve, ThanhToan) phải được
   tạo với QUOTED_IDENTIFIER ON, nếu không mọi INSERT/UPDATE sau đó sẽ lỗi
   "SET options have incorrect settings: 'QUOTED_IDENTIFIER'". */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

USE BusBooking;
GO

/* -----------------------------------------------------------------------------
   1. TR_Ve_DongBoTrangThaiGhe
   - Không còn vé sống -> ghế về Trống, xóa cả HetHanGiu VÀ MaDatChoGiu.
   - Trước đây MaDatChoGiu còn sót lại sau khi hết hạn giữ, khiến đơn mới
     giành lại ghế không được gắn mã (BookingService.DatVeAsync bước 2 chỉ
     cập nhật khi cột NULL).
   -------------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.TR_Ve_DongBoTrangThaiGhe
ON dbo.Ve
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH AnhHuong AS (
        SELECT MaChuyen, MaGhe FROM inserted
        UNION
        SELECT MaChuyen, MaGhe FROM deleted
    )
    UPDATE g
    SET    g.TrangThai = CASE
                            WHEN EXISTS (SELECT 1 FROM dbo.Ve v
                                         WHERE v.MaChuyen = a.MaChuyen AND v.MaGhe = a.MaGhe
                                           AND v.TrangThai = 1) THEN 2
                            WHEN EXISTS (SELECT 1 FROM dbo.Ve v
                                         WHERE v.MaChuyen = a.MaChuyen AND v.MaGhe = a.MaGhe
                                           AND v.TrangThai = 0) THEN 1
                            ELSE 0
                         END,
           g.HetHanGiu = CASE
                            WHEN EXISTS (SELECT 1 FROM dbo.Ve v
                                         WHERE v.MaChuyen = a.MaChuyen AND v.MaGhe = a.MaGhe
                                           AND v.TrangThai IN (0,1)) THEN g.HetHanGiu
                            ELSE NULL
                         END,
           g.MaDatChoGiu = CASE
                            WHEN EXISTS (SELECT 1 FROM dbo.Ve v
                                         WHERE v.MaChuyen = a.MaChuyen AND v.MaGhe = a.MaGhe
                                           AND v.TrangThai IN (0,1)) THEN g.MaDatChoGiu
                            ELSE NULL
                         END
    FROM   dbo.ChuyenXe_Ghe AS g
    JOIN   AnhHuong AS a
           ON a.MaChuyen = g.MaChuyen AND a.MaGhe = g.MaGhe
    WHERE  g.TrangThai <> 3;            -- không đụng vào ghế bị admin khóa
END;
GO

/* -----------------------------------------------------------------------------
   2. TR_ThanhToan_CapNhatDonHang
   - CHỈ phục hồi đơn đang chờ thanh toán (TrangThai = 0).
   - Không đánh dấu vé của đơn đã hủy/hết hạn.

   Chặn kịch bản: đơn hết hạn giữ chỗ, job đã nhả ghế, VNPay vẫn báo thành
   công -> trước đây trigger đưa đơn về "đã thanh toán" dù không còn ghế.
   Giờ đơn giữ nguyên trạng thái hết hạn; PaymentService thấy vậy sẽ tự
   hoàn tiền (xem CapNhatAsync / DonConGiuDuGheAsync).
   -------------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER dbo.TR_ThanhToan_CapNhatDonHang
ON dbo.ThanhToan
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(TrangThai) RETURN;

    -- 1) Chỉ xác nhận đơn còn đang chờ thanh toán
    UPDATE dc
    SET    dc.TrangThai   = 1,
           dc.NgayCapNhat = SYSDATETIME()
    FROM   dbo.DatCho AS dc
    JOIN   inserted AS i ON i.MaDatCho = dc.MaDatCho
    JOIN   deleted  AS d ON d.MaThanhToan = i.MaThanhToan
    WHERE  i.TrangThai = 1
      AND  d.TrangThai <> 1
      AND  dc.TrangThai = 0;          -- KHÔNG phục hồi đơn đã hủy/hết hạn

    -- 2) Chỉ chuyển vé của đơn vừa được xác nhận
    UPDATE v
    SET    v.TrangThai = 1
    FROM   dbo.Ve AS v
    JOIN   inserted AS i ON i.MaDatCho = v.MaDatCho
    JOIN   deleted  AS d ON d.MaThanhToan = i.MaThanhToan
    JOIN   dbo.DatCho AS dc ON dc.MaDatCho = v.MaDatCho
    WHERE  i.TrangThai = 1
      AND  d.TrangThai <> 1
      AND  v.TrangThai = 0
      AND  dc.TrangThai = 1;
END;
GO

PRINT N'=== 10: đã cập nhật trigger đồng bộ ghế và trigger thanh toán ===';
GO

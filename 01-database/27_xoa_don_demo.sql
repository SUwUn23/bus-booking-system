/* =============================================================================
   27 — XÓA DỮ LIỆU SEED DEMO

   Xóa đúng những đơn do 26_seed_don_demo.sql tạo, dựa vào bảng đánh dấu
   dbo._SeedDemo. Không đụng tới đơn thật.

   Thứ tự xóa bắt buộc: ThanhToan -> Ve -> DatCho.
   - Xóa Vé sẽ kích hoạt TR_Ve_DongBoTrangThaiGhe, tự trả ghế về trống.
   - DatCho xóa sau cùng vì Vé và ThanhToan tham chiếu tới nó.

   Sau khi chạy, dashboard trở về đúng trạng thái trước khi seed:
   tỷ lệ lấp đầy 0% và doanh thu T11–T12 trống.
   ============================================================================= */

USE BusBooking;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID('dbo._SeedDemo') IS NULL
BEGIN
    PRINT 'Không có bảng _SeedDemo — chưa từng seed, không có gì để xóa.';
    RETURN;
END;
GO

DECLARE @soDon INT = (SELECT COUNT(*) FROM dbo._SeedDemo);
PRINT CONCAT('Sẽ xóa ', @soDon, ' đơn demo.');

BEGIN TRANSACTION;

    DELETE t
      FROM dbo.ThanhToan t
      JOIN dbo._SeedDemo s ON s.MaDatCho = t.MaDatCho;

    DELETE v
      FROM dbo.Ve v
      JOIN dbo._SeedDemo s ON s.MaDatCho = v.MaDatCho;

    DELETE d
      FROM dbo.DatCho d
      JOIN dbo._SeedDemo s ON s.MaDatCho = d.MaDatCho;

    DELETE FROM dbo._SeedDemo;

COMMIT TRANSACTION;
GO

PRINT '--- Sau khi xóa ---';

SELECT COUNT(*) AS don_con_lai,
       SUM(CASE WHEN TrangThai = 1 THEN 1 ELSE 0 END) AS da_thanh_toan
  FROM dbo.DatCho;

SELECT COUNT(*) AS ghe_da_ban_con_lai
  FROM dbo.ChuyenXe_Ghe WHERE TrangThai = 2;
GO

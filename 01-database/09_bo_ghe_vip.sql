SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* =============================================================================
   09_bo_ghe_vip.sql — Bỏ ghế VIP, mọi ghế đều là ghế thường, cùng một giá
   -----------------------------------------------------------------------------
   Trước đây: Ghe.LoaiGhe = 2 (VIP) được tính giá 1.20 × GiaVeCoBan.
   Bây giờ : tất cả ghế LoaiGhe = 1 và giá mỗi ghế = đúng GiaVeCoBan của chuyến.

   Ba việc phải làm, thiếu việc nào cũng sai:
     1) Đổi loại ghế trong danh mục Ghe.
     2) Sửa giá đã "trải" sẵn ở ChuyenXe_Ghe (91068 dòng đang có giá 1.2×).
     3) Sửa trigger sinh ghế, nếu không chuyến tạo mới vẫn cộng 20%.

   KHÔNG đụng tới Ve.GiaVe / DatCho.TongTien của đơn đã bán — đó là giá đã
   chốt với khách, sửa sẽ làm sai lịch sử.
   ============================================================================= */
USE BusBooking;
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

BEGIN TRAN;

/* 1) Danh mục ghế: bỏ phân biệt VIP */
UPDATE dbo.Ghe
SET    LoaiGhe = 1
WHERE  LoaiGhe <> 1;

PRINT N'  Đã đổi ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + N' ghế VIP thành ghế thường.';

/* 2) Tồn kho ghế của mọi chuyến: đồng giá theo giá cơ bản của chuyến */
UPDATE g
SET    g.GiaVe = c.GiaVeCoBan
FROM   dbo.ChuyenXe_Ghe AS g
JOIN   dbo.ChuyenXe    AS c ON c.MaChuyen = g.MaChuyen
WHERE  g.GiaVe <> c.GiaVeCoBan;

PRINT N'  Đã đồng giá ' + CAST(@@ROWCOUNT AS VARCHAR(10)) + N' dòng ChuyenXe_Ghe.';

COMMIT;
GO

/* 3) Trigger sinh ghế: bỏ hệ số 1.20 */
CREATE OR ALTER TRIGGER dbo.TR_ChuyenXe_SinhGhe
ON dbo.ChuyenXe
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ChuyenXe_Ghe (MaChuyen, MaGhe, GiaVe, TrangThai)
    SELECT  i.MaChuyen,
            g.MaGhe,
            i.GiaVeCoBan,          -- mọi ghế cùng giá, không còn phụ thu VIP
            0
    FROM inserted AS i
    JOIN dbo.Ghe AS g ON g.MaXe = i.MaXe;
END;
GO

PRINT N'09_bo_ghe_vip.sql: xong.';
GO

/* =============================================================================
   20 - BẢO MẬT & TOÀN VẸN DỮ LIỆU (đợt 3)
   -----------------------------------------------------------------------------
   Mỗi đơn chỉ được đánh giá một lần. Kiểm tra ở tầng ứng dụng là check-then-act:
   hai tab / hai request gửi cùng lúc đều thấy "chưa đánh giá" rồi cùng INSERT.
   Unique index có lọc dưới đây để SQL Server chặn ở tầng cuối.

   Chạy:  sqlcmd -S . -E -I -d BusBooking -i 20_bao_mat_3.sql
   (BẮT BUỘC có -I: thiếu SET QUOTED_IDENTIFIER ON sẽ lỗi 1934 trên bảng có
    filtered index)
   ============================================================================= */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

USE BusBooking;
GO

/* ---- 1. Mỗi đơn tối đa một đánh giá ----------------------------------------
   Migration 17 đã tạo UX_DanhGia_DatCho; script này chỉ tạo nếu CHƯA có bất kỳ
   unique index nào trên cột MaDatCho (tránh hai index trùng nhau). */
IF NOT EXISTS (
    SELECT 1
    FROM   sys.indexes AS i
    JOIN   sys.index_columns AS ic
           ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    JOIN   sys.columns AS c
           ON c.object_id = ic.object_id AND c.column_id = ic.column_id
    WHERE  i.object_id = OBJECT_ID('dbo.DanhGia')
      AND  i.is_unique = 1
      AND  c.name = 'MaDatCho'
)
BEGIN
    /* Dọn dữ liệu trùng (nếu có) trước khi tạo unique index:
       giữ lại bản ghi sớm nhất của mỗi đơn. */
    ;WITH trung AS (
        SELECT MaDanhGia,
               ROW_NUMBER() OVER (PARTITION BY MaDatCho ORDER BY MaDanhGia) AS SoThuTu
        FROM   dbo.DanhGia
        WHERE  MaDatCho IS NOT NULL
    )
    DELETE d FROM dbo.DanhGia AS d
    JOIN   trung AS t ON t.MaDanhGia = d.MaDanhGia
    WHERE  t.SoThuTu > 1;

    CREATE UNIQUE INDEX UX_DanhGia_MaDatCho
        ON dbo.DanhGia (MaDatCho)
        WHERE MaDatCho IS NOT NULL;

    PRINT N'  + Tạo UX_DanhGia_MaDatCho';
END
ELSE
    PRINT N'  = Đã có unique index trên DanhGia(MaDatCho), bỏ qua.';
GO

/* ---- 2. Mã đơn không được trùng ------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UQ_DatCho_MaCode' AND object_id = OBJECT_ID('dbo.DatCho'))
BEGIN
    ALTER TABLE dbo.DatCho
        ADD CONSTRAINT UQ_DatCho_MaCode UNIQUE (MaCode);
END
GO

/* ---- 3. Điểm đánh giá luôn nằm trong khoảng 1..5 --------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = 'CK_DanhGia_SoSao' AND parent_object_id = OBJECT_ID('dbo.DanhGia'))
BEGIN
    ALTER TABLE dbo.DanhGia WITH NOCHECK
        ADD CONSTRAINT CK_DanhGia_SoSao CHECK (SoSao BETWEEN 1 AND 5);
END
GO

PRINT N'20_bao_mat_3.sql: đã áp dụng xong.';
GO

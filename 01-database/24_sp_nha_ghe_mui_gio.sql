/* =============================================================================
   24_sp_nha_ghe_mui_gio.sql
   Sua sp_NhaGheHetHan de khong phu thuoc mui gio cua may chu SQL Server.

   VAN DE
   -------
   Ung dung ghi moi moc thoi gian nghiep vu bang gio Viet Nam (MuiGio.Now,
   UTC+7). Nhung sp_NhaGheHetHan lai so sanh voi SYSDATETIME() — dong ho cua
   may chu SQL. Neu may chu dat mui gio UTC thi "now" cua SQL cham hon 7 gio,
   nen dieu kien `HetHanGiu < @now` khong bao gio dung trong 7 gio dau:
   ghe het han khong duoc nha, khach khac khong dat duoc.

   CACH SUA
   --------
   Them tham so @now. Worker truyen MuiGio.Now xuong. Neu khong truyen
   (goi tay, hoac script cu) thi van lay SYSDATETIME() nhu truoc — khong
   pha vo cach goi cu.
   ============================================================================= */

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* KHÔNG có "USE BusBooking" ở đây: database production trên MonsterASP tên khác
   (ví dụ db76311). Hãy chọn đúng database trong SSMS trước khi chạy, hoặc dùng
   sqlcmd -d <ten_db>. Script sẽ áp vào database đang được chọn. */

CREATE OR ALTER PROCEDURE dbo.sp_NhaGheHetHan
    @now DATETIME2(0) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    /* App luon truyen gio Viet Nam. Chi khi goi tay moi dung dong ho may chu. */
    IF @now IS NULL
        SET @now = SYSDATETIME();

    /* 1) Huy cac ve "cho thanh toan" thuoc ghe da qua han giu.
          Trigger TR_Ve_DongBoTrangThaiGhe se tu dua ghe ve trang thai Trong. */
    UPDATE v
    SET    v.TrangThai = 3
    FROM   dbo.Ve AS v
    JOIN   dbo.ChuyenXe_Ghe AS g
           ON g.MaChuyen = v.MaChuyen AND g.MaGhe = v.MaGhe
    WHERE  v.TrangThai = 0
      AND  g.TrangThai = 1
      AND  g.HetHanGiu < @now;

    /* 2) Danh dau don dat cho het han */
    UPDATE dc
    SET    dc.TrangThai   = 3,
           dc.NgayCapNhat = @now
    FROM   dbo.DatCho AS dc
    WHERE  dc.TrangThai = 0
      AND  dc.HetHanThanhToan < @now;

    /* 3) Nha cac ghe "mo coi" (giu cho nhung khong con ve song nao) */
    UPDATE g
    SET    g.TrangThai   = 0,
           g.HetHanGiu   = NULL,
           g.MaDatChoGiu = NULL
    FROM   dbo.ChuyenXe_Ghe AS g
    WHERE  g.TrangThai = 1
      AND  g.HetHanGiu < @now;
END;
GO

PRINT N'=== Da cap nhat sp_NhaGheHetHan (nhan @now) ===';
GO

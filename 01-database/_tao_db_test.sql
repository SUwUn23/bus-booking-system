/* =============================================================================
   _tao_db_test.sql
   Tao CSDL test rieng cho integration test dong thoi (GiuChoDongThoiTests).

   Vi sao phai nhan ban: test can dung trigger TR_Ve_ChanDatTrungGhe,
   TR_Ve_DongBoTrangThaiGhe va unique index UX_Ve_Chuyen_Ghe_ConSong — nhung thu
   ma `EnsureCreated()` cua EF KHONG tao ra. Nhan ban CSDL dang chay thi giu nguyen
   100% luoc do.

   Cach dung (chay tren may co SQL Server, KHONG chay tren production):
       sqlcmd -S .\SQLEXPRESS -i _tao_db_test.sql
   hoac mo bang SSMS va Execute.

   Duong dan file lay tu SERVERPROPERTY nen script chay duoc tren may khac.
   Sau khi xong, dat bien moi truong roi chay test:
       BUSBOOKING_TEST_CONN="Server=.\SQLEXPRESS;Database=BusBooking_Test;Trusted_Connection=True;Encrypt=False"
       dotnet test BusBooking.Tests --filter FullyQualifiedName~GiuChoDongThoi

   Don dep:
       DROP DATABASE BusBooking_Test;
   ============================================================================= */

SET NOCOUNT ON;
GO

DECLARE @nguon  SYSNAME = N'BusBooking';        -- CSDL dang chay tren may dev
DECLARE @dich   SYSNAME = N'BusBooking_Test';   -- CSDL test se tao
DECLARE @data   NVARCHAR(400) = CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS NVARCHAR(400));
DECLARE @bak    NVARCHAR(400) = CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(400));
DECLARE @tepBak NVARCHAR(400);
DECLARE @sql    NVARCHAR(MAX);

IF DB_ID(@nguon) IS NULL
BEGIN
    RAISERROR(N'Khong tim thay CSDL nguon %s.', 16, 1, @nguon);
    RETURN;
END

/* SERVERPROPERTY co the tra ve duong dan KHONG co dau "\" o cuoi -> tu bo sung,
   neu khong se thanh "...\BackupBusBooking_test.bak" (sai duong dan). */
IF RIGHT(@data, 1) <> N'\' SET @data += N'\';
IF RIGHT(@bak, 1) <> N'\'  SET @bak  += N'\';

SET @tepBak = @bak + @nguon + N'_test.bak';

/* 1) BACKUP TRUOC — neu backup loi thi CSDL test cu van con nguyen */
SET @sql = N'BACKUP DATABASE ' + QUOTENAME(@nguon)
         + N' TO DISK = N''' + REPLACE(@tepBak, N'''', N'''''') + N''''
         + N' WITH INIT, COPY_ONLY;';
EXEC (@sql);

/* 2) Xoa ban test cu (neu co) */
IF DB_ID(@dich) IS NOT NULL
BEGIN
    SET @sql = N'ALTER DATABASE ' + QUOTENAME(@dich) + N' SET SINGLE_USER WITH ROLLBACK IMMEDIATE;'
             + N'DROP DATABASE ' + QUOTENAME(@dich) + N';';
    EXEC (@sql);
END

/* 3) Restore thanh CSDL test, dat file vao thu muc du lieu mac dinh */
SET @sql = N'RESTORE DATABASE ' + QUOTENAME(@dich)
         + N' FROM DISK = N''' + REPLACE(@tepBak, N'''', N'''''') + N''''
         + N' WITH MOVE N''' + @nguon + N''' TO N''' + @data + @dich + N'.mdf'','
         + N'      MOVE N''' + @nguon + N'_log'' TO N''' + @data + @dich + N'_log.ldf'','
         + N'      REPLACE;';
EXEC (@sql);

/* 4) Kiem tra: phai co trigger va unique index chong ban trung ghe.
      Dung USE trong cung batch de DB_NAME() phan anh dung CSDL test. */
SET @sql = N'USE ' + QUOTENAME(@dich) + N';
    SELECT DB_NAME() AS DatabaseTest,
           (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled = 0) AS SoTrigger,
           (SELECT COUNT(*) FROM sys.indexes
            WHERE name = ''UX_Ve_Chuyen_Ghe_ConSong'') AS CoUniqueIndex;';
EXEC (@sql);
GO

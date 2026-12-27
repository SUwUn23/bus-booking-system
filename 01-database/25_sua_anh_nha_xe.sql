/* =============================================================================
   25 — SỬA ĐƯỜNG DẪN ẢNH NHÀ XE

   Vì sao có file này:
     Cột NhaXe.AnhUrl từng trỏ tới URL ngoài (ảnh đã chết) nên thẻ nhà xe hiện
     biểu tượng ảnh hỏng kèm tên. Bản sửa trước chỉ là UPDATE trên database local,
     nên database trên host vẫn giữ giá trị cũ → ảnh hỏng khi deploy.

   Chạy trên database của host (db76311), không phải BusBooking local.
   Ảnh tương ứng đã có sẵn trong wwwroot/images/nhaxe/ của bản publish.
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/cao-nguyen-800.webp'  WHERE MaCode = 'CN';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/dong-bang-800.webp'   WHERE MaCode = 'DB';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/dong-bac-800.webp'    WHERE MaCode = 'DBL';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/hong-ha-800.webp'     WHERE MaCode = 'HHL';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/hai-van-800.webp'     WHERE MaCode = 'HV';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/phuong-nam-800.webp'  WHERE MaCode = 'PN';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/thang-long-800.webp'  WHERE MaCode = 'TL';
UPDATE dbo.NhaXe SET AnhUrl = '/images/nhaxe/tay-nguyen-800.webp'  WHERE MaCode = 'TNG';
GO

/* Kiểm tra: không còn dòng nào trỏ ra ngoài */
SELECT MaCode, AnhUrl
FROM dbo.NhaXe
WHERE AnhUrl IS NOT NULL AND AnhUrl NOT LIKE '/images/nhaxe/%';
GO

/* =============================================================================
   BusBooking - TOÀN BỘ SCRIPT CSDL GỘP LẠI ĐỂ DEPLOY
   -----------------------------------------------------------------------------
   Dùng khi đưa lên hosting (SmarterASP.NET, Azure, VPS...):
     1. Tạo database TRƯỚC bằng bảng điều khiển của hosting.
     2. Mở database đó bằng SSMS / công cụ SQL web của hosting.
     3. Chạy DUY NHẤT tệp này. Script chạy trong database đang chọn,
        KHÔNG tạo database và KHÔNG có lệnh USE.

   Thứ tự: 01 lược đồ -> 02 dữ liệu mẫu -> 03..24 các bản vá.

   CHẠY MỘT LẦN trên CSDL trắng. Chạy lại lần hai sẽ báo "There is already an
   object named ..." / "index already exists" / trùng khóa ở phần dữ liệu mẫu —
   KHÔNG làm hỏng dữ liệu nhưng rất ồn. Muốn nạp lại sạch thì tạo CSDL mới rồi
   chạy lại, đừng chạy đè.

   Tệp này được sinh tự động. Đừng sửa trực tiếp - sửa file 01..24 rồi chạy:
       python tools/gop-script-sql.py
   ============================================================================= */
SET NOCOUNT ON;
GO


/* ================= 01_schema.sql ================= */

PRINT N'>>> 01_schema.sql';
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* =============================================================================
   HỆ THỐNG ĐẶT VÉ XE KHÁCH LIÊN TỈNH
   Script tạo lược đồ CSDL - SQL Server 2019 trở lên
   -----------------------------------------------------------------------------
   NGUYÊN TẮC THIẾT KẾ:
   1. Tách "ghế vật lý" (Ghe - thuộc về xe) khỏi "tồn kho ghế theo chuyến"
      (ChuyenXe_Ghe). Đây là điểm mấu chốt để giải quyết bài toán tranh chấp:
      mỗi ghế của mỗi chuyến là MỘT DÒNG RIÊNG -> khóa được ở mức dòng.
   2. Mọi bảng nghiệp vụ có RowVersion để hỗ trợ optimistic concurrency.
   3. Tiền tệ dùng DECIMAL(18,0) cho VND (không có phần lẻ) - KHÔNG dùng FLOAT/MONEY.
   4. Trạng thái dùng TINYINT + CHECK constraint (nhẹ, dễ index) thay vì NVARCHAR.
   5. Có UNIQUE INDEX có điều kiện làm "chốt chặn cuối" chống bán trùng ghế.
   ============================================================================= */

GO
/* Bắt buộc cho filtered index / indexed view. SSMS mặc định ON,
   nhưng sqlcmd mặc định OFF -> phải set tường minh để script chạy được ở cả hai. */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

/* -----------------------------------------------------------------------------
   1. BẾN XE  (danh mục địa điểm đi / đến)
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.BenXe
(
    MaBen       INT IDENTITY(1,1) NOT NULL,
    MaCode      VARCHAR(10)       NOT NULL,          -- SGN, DLT, NTR...
    TenBen      NVARCHAR(100)     NOT NULL,
    TinhThanh   NVARCHAR(100)     NOT NULL,
    DiaChi      NVARCHAR(200)     NULL,
    TrangThai   TINYINT           NOT NULL CONSTRAINT DF_BenXe_TrangThai DEFAULT (1),

    CONSTRAINT PK_BenXe PRIMARY KEY CLUSTERED (MaBen),
    CONSTRAINT UQ_BenXe_MaCode UNIQUE (MaCode),
    CONSTRAINT CK_BenXe_TrangThai CHECK (TrangThai IN (0,1))
);
GO

/* -----------------------------------------------------------------------------
   2. TUYẾN XE
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.TuyenXe
(
    MaTuyen       INT IDENTITY(1,1) NOT NULL,
    MaCode        VARCHAR(20)       NOT NULL,        -- SGN-DLT
    TenTuyen      NVARCHAR(200)     NOT NULL,
    MaBenDi       INT               NOT NULL,
    MaBenDen      INT               NOT NULL,
    KhoangCachKm  DECIMAL(6,1)      NULL,
    ThoiGianPhut  INT               NULL,            -- thời gian di chuyển dự kiến
    TrangThai     TINYINT           NOT NULL CONSTRAINT DF_TuyenXe_TrangThai DEFAULT (1),

    CONSTRAINT PK_TuyenXe PRIMARY KEY CLUSTERED (MaTuyen),
    CONSTRAINT UQ_TuyenXe_MaCode UNIQUE (MaCode),
    CONSTRAINT FK_TuyenXe_BenDi  FOREIGN KEY (MaBenDi)  REFERENCES dbo.BenXe (MaBen),
    CONSTRAINT FK_TuyenXe_BenDen FOREIGN KEY (MaBenDen) REFERENCES dbo.BenXe (MaBen),
    CONSTRAINT CK_TuyenXe_KhacBen CHECK (MaBenDi <> MaBenDen),
    CONSTRAINT CK_TuyenXe_ThoiGian CHECK (ThoiGianPhut IS NULL OR ThoiGianPhut > 0)
);
GO
CREATE INDEX IX_TuyenXe_BenDi_BenDen ON dbo.TuyenXe (MaBenDi, MaBenDen) WHERE TrangThai = 1;
GO

/* -----------------------------------------------------------------------------
   3. XE  (phương tiện vật lý)
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.Xe
(
    MaXe       INT IDENTITY(1,1) NOT NULL,
    BienSo     VARCHAR(15)       NOT NULL,
    LoaiXe     NVARCHAR(50)      NOT NULL,           -- Giường nằm 40 chỗ, Limousine 22 chỗ
    SoTang     TINYINT           NOT NULL CONSTRAINT DF_Xe_SoTang DEFAULT (1),
    SoGhe      SMALLINT          NOT NULL,
    TrangThai  TINYINT           NOT NULL CONSTRAINT DF_Xe_TrangThai DEFAULT (1),

    CONSTRAINT PK_Xe PRIMARY KEY CLUSTERED (MaXe),
    CONSTRAINT UQ_Xe_BienSo UNIQUE (BienSo),
    CONSTRAINT CK_Xe_SoGhe CHECK (SoGhe BETWEEN 4 AND 80)
);
GO

/* -----------------------------------------------------------------------------
   4. GHẾ  (sơ đồ ghế vật lý của từng xe - "template")
      Không chứa trạng thái bán. Trạng thái bán nằm ở ChuyenXe_Ghe.
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.Ghe
(
    MaGhe    INT IDENTITY(1,1) NOT NULL,
    MaXe     INT               NOT NULL,
    SoGhe    VARCHAR(5)        NOT NULL,             -- A01, A02, B01...
    Tang     TINYINT           NOT NULL CONSTRAINT DF_Ghe_Tang DEFAULT (1),
    ViTri    SMALLINT          NOT NULL,             -- thứ tự hiển thị trên sơ đồ
    LoaiGhe  TINYINT           NOT NULL CONSTRAINT DF_Ghe_LoaiGhe DEFAULT (1),
                                                     -- 1: ghế thường, 2: VIP/giường tầng dưới

    CONSTRAINT PK_Ghe PRIMARY KEY CLUSTERED (MaGhe),
    CONSTRAINT FK_Ghe_Xe FOREIGN KEY (MaXe) REFERENCES dbo.Xe (MaXe),
    CONSTRAINT UQ_Ghe_Xe_SoGhe UNIQUE (MaXe, SoGhe),
    CONSTRAINT CK_Ghe_LoaiGhe CHECK (LoaiGhe IN (1,2))
);
GO

/* -----------------------------------------------------------------------------
   5. CHUYẾN XE  (một tuyến + một xe + một ngày + một giờ khởi hành)
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.ChuyenXe
(
    MaChuyen      INT IDENTITY(1,1) NOT NULL,
    MaTuyen       INT               NOT NULL,
    MaXe          INT               NOT NULL,
    NgayDi        DATE              NOT NULL,
    GioKhoiHanh   TIME(0)           NOT NULL,
    GioDenDuKien  DATETIME2(0)      NULL,
    GiaVeCoBan    DECIMAL(18,0)     NOT NULL,
    TrangThai     TINYINT           NOT NULL CONSTRAINT DF_ChuyenXe_TrangThai DEFAULT (1),
                                                     -- 0: hủy, 1: mở bán, 2: đóng bán, 3: hoàn tất
    GhiChu        NVARCHAR(255)     NULL,
    NgayTao       DATETIME2(0)      NOT NULL CONSTRAINT DF_ChuyenXe_NgayTao DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_ChuyenXe PRIMARY KEY CLUSTERED (MaChuyen),
    CONSTRAINT FK_ChuyenXe_Tuyen FOREIGN KEY (MaTuyen) REFERENCES dbo.TuyenXe (MaTuyen),
    CONSTRAINT FK_ChuyenXe_Xe    FOREIGN KEY (MaXe)    REFERENCES dbo.Xe (MaXe),
    CONSTRAINT CK_ChuyenXe_Gia   CHECK (GiaVeCoBan > 0),
    CONSTRAINT CK_ChuyenXe_TrangThai CHECK (TrangThai IN (0,1,2,3))
);
GO
-- Một xe không thể chạy 2 chuyến cùng tuyến/ngày/giờ
CREATE UNIQUE INDEX UX_ChuyenXe_Tuyen_Xe_Ngay_Gio
    ON dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh);
-- Index phục vụ tìm kiếm: WHERE NgayDi = ? AND MaTuyen = ?
CREATE INDEX IX_ChuyenXe_TimKiem
    ON dbo.ChuyenXe (NgayDi, MaTuyen)
    INCLUDE (GioKhoiHanh, GiaVeCoBan, MaXe, TrangThai);
GO

/* -----------------------------------------------------------------------------
   6. KHÁCH HÀNG
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.KhachHang
(
    MaKhachHang  INT IDENTITY(1,1) NOT NULL,
    HoTen        NVARCHAR(100)     NOT NULL,
    SoDienThoai  VARCHAR(15)       NOT NULL,
    Email        VARCHAR(150)      NULL,
    MatKhauHash  VARCHAR(255)      NULL,             -- NULL = khách vãng lai (không tài khoản)
    NgaySinh     DATE              NULL,
    GioiTinh     TINYINT           NULL,             -- 0: nữ, 1: nam, 2: khác
    DiaChi       NVARCHAR(255)     NULL,
    DiemTichLuy  INT               NOT NULL CONSTRAINT DF_KhachHang_Diem DEFAULT (0),
    NgayTao      DATETIME2(0)      NOT NULL CONSTRAINT DF_KhachHang_NgayTao DEFAULT (SYSDATETIME()),
    TrangThai    TINYINT           NOT NULL CONSTRAINT DF_KhachHang_TrangThai DEFAULT (1),

    CONSTRAINT PK_KhachHang PRIMARY KEY CLUSTERED (MaKhachHang),
    CONSTRAINT UQ_KhachHang_SoDienThoai UNIQUE (SoDienThoai),
    CONSTRAINT CK_KhachHang_SDT CHECK (LEN(SoDienThoai) BETWEEN 9 AND 12)
);
GO
CREATE UNIQUE INDEX UX_KhachHang_Email ON dbo.KhachHang (Email) WHERE Email IS NOT NULL;
GO

/* -----------------------------------------------------------------------------
   7. ĐẶT CHỖ  (header của đơn hàng - gom nhiều vé + 1 lần thanh toán)
      Có bảng này thì: 1 đơn 4 vé -> 1 giao dịch VNPay, không phải 4.
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.DatCho
(
    MaDatCho         INT IDENTITY(1,1) NOT NULL,
    MaCode           VARCHAR(20)       NOT NULL,     -- BK20261023-0001 (hiển thị cho khách)
    MaKhachHang      INT               NOT NULL,
    MaChuyen         INT               NOT NULL,
    SoLuongVe        TINYINT           NOT NULL,
    TongTien         DECIMAL(18,0)     NOT NULL,
    TrangThai        TINYINT           NOT NULL CONSTRAINT DF_DatCho_TrangThai DEFAULT (0),
                                                     -- 0: chờ thanh toán, 1: đã thanh toán,
                                                     -- 2: đã hủy, 3: hết hạn giữ chỗ
    HetHanThanhToan  DATETIME2(0)      NULL,
    NgayTao          DATETIME2(0)      NOT NULL CONSTRAINT DF_DatCho_NgayTao DEFAULT (SYSDATETIME()),
    NgayCapNhat      DATETIME2(0)      NULL,
    RowVersion       ROWVERSION        NOT NULL,

    CONSTRAINT PK_DatCho PRIMARY KEY CLUSTERED (MaDatCho),
    CONSTRAINT UQ_DatCho_MaCode UNIQUE (MaCode),
    CONSTRAINT FK_DatCho_KhachHang FOREIGN KEY (MaKhachHang) REFERENCES dbo.KhachHang (MaKhachHang),
    CONSTRAINT FK_DatCho_Chuyen    FOREIGN KEY (MaChuyen)    REFERENCES dbo.ChuyenXe (MaChuyen),
    CONSTRAINT CK_DatCho_SoLuong   CHECK (SoLuongVe BETWEEN 1 AND 10),
    CONSTRAINT CK_DatCho_TongTien  CHECK (TongTien >= 0)
);
GO
CREATE INDEX IX_DatCho_KhachHang ON dbo.DatCho (MaKhachHang, NgayTao DESC);
CREATE INDEX IX_DatCho_ChoHetHan ON dbo.DatCho (TrangThai, HetHanThanhToan)
    WHERE TrangThai = 0;                             -- filtered index: chỉ quét đơn đang chờ
GO

/* -----------------------------------------------------------------------------
   8. TỒN KHO GHẾ THEO CHUYẾN  <<< BẢNG QUAN TRỌNG NHẤT CHO BÀI TOÁN TRANH CHẤP
      Mỗi (MaChuyen, MaGhe) là 1 dòng duy nhất -> UPDATE có điều kiện = khóa dòng.
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.ChuyenXe_Ghe
(
    MaChuyenGhe  BIGINT IDENTITY(1,1) NOT NULL,
    MaChuyen     INT               NOT NULL,
    MaGhe        INT               NOT NULL,
    GiaVe        DECIMAL(18,0)     NOT NULL,         -- giá riêng của ghế trong chuyến (VIP cao hơn)
    TrangThai    TINYINT           NOT NULL CONSTRAINT DF_CXG_TrangThai DEFAULT (0),
                                                     -- 0: trống, 1: đang giữ chỗ, 2: đã bán, 3: khóa
    MaDatChoGiu  INT               NULL,             -- đơn nào đang giữ ghế
    HetHanGiu    DATETIME2(0)      NULL,             -- hết hạn giữ chỗ -> tự nhả
    RowVersion   ROWVERSION        NOT NULL,

    CONSTRAINT PK_ChuyenXe_Ghe PRIMARY KEY CLUSTERED (MaChuyenGhe),
    CONSTRAINT UQ_CXG_Chuyen_Ghe UNIQUE (MaChuyen, MaGhe),
    CONSTRAINT FK_CXG_Chuyen FOREIGN KEY (MaChuyen)    REFERENCES dbo.ChuyenXe (MaChuyen),
    CONSTRAINT FK_CXG_Ghe    FOREIGN KEY (MaGhe)       REFERENCES dbo.Ghe (MaGhe),
    CONSTRAINT FK_CXG_DatCho FOREIGN KEY (MaDatChoGiu) REFERENCES dbo.DatCho (MaDatCho),
    CONSTRAINT CK_CXG_TrangThai CHECK (TrangThai IN (0,1,2,3)),
    CONSTRAINT CK_CXG_Gia CHECK (GiaVe > 0)
);
GO
-- Index chính phục vụ vẽ sơ đồ ghế + đếm ghế trống
CREATE INDEX IX_CXG_Chuyen_TrangThai
    ON dbo.ChuyenXe_Ghe (MaChuyen, TrangThai)
    INCLUDE (MaGhe, GiaVe);
GO

/* -----------------------------------------------------------------------------
   9. VÉ  (mỗi ghế của mỗi chuyến = 1 vé)
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.Ve
(
    MaVe           BIGINT IDENTITY(1,1) NOT NULL,
    MaVeDienTu     UNIQUEIDENTIFIER    NOT NULL CONSTRAINT DF_Ve_MaVeDienTu DEFAULT (NEWID()),
                                                     -- dùng để sinh QR, không lộ ID tuần tự
    MaDatCho       INT                 NOT NULL,
    MaChuyen       INT                 NOT NULL,
    MaGhe          INT                 NOT NULL,
    MaKhachHang    INT                 NOT NULL,
    TenHanhKhach   NVARCHAR(100)       NULL,         -- người đi thực tế (có thể khác người đặt)
    SdtHanhKhach   VARCHAR(15)         NULL,
    GiaVe          DECIMAL(18,0)       NOT NULL,
    TrangThai      TINYINT             NOT NULL CONSTRAINT DF_Ve_TrangThai DEFAULT (0),
                                                     -- 0: chờ thanh toán, 1: đã thanh toán (hợp lệ),
                                                     -- 2: đã sử dụng (đã lên xe), 3: đã hủy
    NgayTao        DATETIME2(0)        NOT NULL CONSTRAINT DF_Ve_NgayTao DEFAULT (SYSDATETIME()),
    NgaySuDung     DATETIME2(0)        NULL,
    RowVersion     ROWVERSION          NOT NULL,

    CONSTRAINT PK_Ve PRIMARY KEY CLUSTERED (MaVe),
    CONSTRAINT UQ_Ve_MaVeDienTu UNIQUE (MaVeDienTu),
    CONSTRAINT FK_Ve_DatCho    FOREIGN KEY (MaDatCho)    REFERENCES dbo.DatCho (MaDatCho),
    CONSTRAINT FK_Ve_Chuyen    FOREIGN KEY (MaChuyen)    REFERENCES dbo.ChuyenXe (MaChuyen),
    CONSTRAINT FK_Ve_Ghe       FOREIGN KEY (MaGhe)       REFERENCES dbo.Ghe (MaGhe),
    CONSTRAINT FK_Ve_KhachHang FOREIGN KEY (MaKhachHang) REFERENCES dbo.KhachHang (MaKhachHang),
    CONSTRAINT CK_Ve_TrangThai CHECK (TrangThai IN (0,1,2,3)),
    CONSTRAINT CK_Ve_Gia CHECK (GiaVe > 0)
);
GO
/* CHỐT CHẶN CUỐI CÙNG Ở MỨC CSDL:
   Không thể tồn tại 2 vé "còn sống" (chờ TT / đã TT / đã dùng) trên cùng 1 ghế.
   Dù tầng ứng dụng có bug, DB vẫn từ chối. */
CREATE UNIQUE INDEX UX_Ve_Chuyen_Ghe_ConSong
    ON dbo.Ve (MaChuyen, MaGhe)
    WHERE TrangThai <> 3;
GO
CREATE INDEX IX_Ve_DatCho ON dbo.Ve (MaDatCho);
CREATE INDEX IX_Ve_Chuyen_TrangThai ON dbo.Ve (MaChuyen, TrangThai);
GO

/* -----------------------------------------------------------------------------
   10. THANH TOÁN
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.ThanhToan
(
    MaThanhToan   BIGINT IDENTITY(1,1) NOT NULL,
    MaDatCho      INT               NOT NULL,
    PhuongThuc    VARCHAR(20)       NOT NULL,        -- VNPAY, MOMO, CASH
    SoTien        DECIMAL(18,0)     NOT NULL,
    MaGiaoDich    VARCHAR(50)       NOT NULL,        -- vnp_TxnRef (do ta sinh, phải unique)
    MaGiaoDichNH  VARCHAR(50)       NULL,            -- vnp_TransactionNo (do VNPay sinh)
    MaNganHang    VARCHAR(50)       NULL,            -- vnp_BankCode
    TrangThai     TINYINT           NOT NULL CONSTRAINT DF_ThanhToan_TrangThai DEFAULT (0),
                                                     -- 0: khởi tạo, 1: thành công, 2: thất bại, 3: hoàn tiền
    MaPhanHoi     VARCHAR(10)       NULL,            -- vnp_ResponseCode
    ThongDiep     NVARCHAR(255)     NULL,
    DuLieuTho     NVARCHAR(MAX)     NULL,            -- raw query string để đối soát / debug
    ThoiGianTao   DATETIME2(0)      NOT NULL CONSTRAINT DF_ThanhToan_ThoiGianTao DEFAULT (SYSDATETIME()),
    ThoiGianTT    DATETIME2(0)      NULL,

    CONSTRAINT PK_ThanhToan PRIMARY KEY CLUSTERED (MaThanhToan),
    CONSTRAINT UQ_ThanhToan_MaGiaoDich UNIQUE (MaGiaoDich),
    CONSTRAINT FK_ThanhToan_DatCho FOREIGN KEY (MaDatCho) REFERENCES dbo.DatCho (MaDatCho),
    CONSTRAINT CK_ThanhToan_SoTien CHECK (SoTien >= 0),
    CONSTRAINT CK_ThanhToan_TrangThai CHECK (TrangThai IN (0,1,2,3))
);
GO
CREATE INDEX IX_ThanhToan_ThoiGian ON dbo.ThanhToan (ThoiGianTT) INCLUDE (SoTien, TrangThai);
GO

/* -----------------------------------------------------------------------------
   11. NHẬT KÝ HỆ THỐNG  (audit trail - bắt buộc với hệ thống có tiền)
   -------------------------------------------------------------------------- */
CREATE TABLE dbo.NhatKyHeThong
(
    MaNhatKy      BIGINT IDENTITY(1,1) NOT NULL,
    Bang          VARCHAR(50)       NOT NULL,
    MaBanGhi      VARCHAR(50)       NOT NULL,
    HanhDong      VARCHAR(10)       NOT NULL,        -- INSERT / UPDATE / DELETE
    DuLieuCu      NVARCHAR(MAX)     NULL,
    DuLieuMoi     NVARCHAR(MAX)     NULL,
    NguoiThucHien NVARCHAR(100)     NULL CONSTRAINT DF_NhatKy_Nguoi DEFAULT (SUSER_SNAME()),
    ThoiDiem      DATETIME2(0)      NOT NULL CONSTRAINT DF_NhatKy_ThoiDiem DEFAULT (SYSDATETIME()),

    CONSTRAINT PK_NhatKyHeThong PRIMARY KEY CLUSTERED (MaNhatKy)
);
GO
CREATE INDEX IX_NhatKy_Bang_MaBanGhi ON dbo.NhatKyHeThong (Bang, MaBanGhi, ThoiDiem DESC);
GO

/* =============================================================================
   TRIGGER 1: Tự sinh sơ đồ ghế khi tạo chuyến xe
   -> Admin chỉ cần tạo ChuyenXe, hệ thống tự "trải" toàn bộ ghế của xe đó
      thành các dòng tồn kho trạng thái Trống.
   ============================================================================= */
CREATE OR ALTER TRIGGER dbo.TR_ChuyenXe_SinhGhe
ON dbo.ChuyenXe
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    /* Mọi ghế cùng một giá = GiaVeCoBan (không còn ghế VIP hệ số 1.20). */
    INSERT INTO dbo.ChuyenXe_Ghe (MaChuyen, MaGhe, GiaVe, TrangThai)
    SELECT  i.MaChuyen,
            g.MaGhe,
            i.GiaVeCoBan,
            0
    FROM inserted AS i
    JOIN dbo.Ghe AS g ON g.MaXe = i.MaXe;
END;
GO

/* =============================================================================
   TRIGGER 2: Chống đặt trùng ghế (lớp bảo vệ thứ 2, sau UNIQUE INDEX)
   -> Cho thông báo lỗi thân thiện thay vì lỗi index khô khan.
   ============================================================================= */
CREATE OR ALTER TRIGGER dbo.TR_Ve_ChanDatTrungGhe
ON dbo.Ve
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (
        SELECT 1
        FROM inserted AS i
        JOIN dbo.Ve AS v
             ON  v.MaChuyen = i.MaChuyen
             AND v.MaGhe    = i.MaGhe
             AND v.MaVe    <> i.MaVe
        WHERE i.TrangThai <> 3           -- vé mới còn "sống"
          AND v.TrangThai <> 3           -- vé cũ còn "sống"
    )
    BEGIN
        /* Cố tình KHÔNG gọi ROLLBACK TRANSACTION ở đây:
           - Với AFTER trigger, RAISERROR severity >= 11 sẽ tự rollback RIÊNG câu lệnh.
           - Nếu gọi ROLLBACK, toàn bộ transaction của ứng dụng sẽ chết theo,
             khiến tầng C# không thể trả về thông báo thân thiện cho khách.
           -> Chốt chặn cứng vẫn là UNIQUE INDEX UX_Ve_Chuyen_Ghe_ConSong. */
        RAISERROR (N'Ghế này đã có vé hợp lệ khác. Vui lòng chọn ghế khác.', 16, 1);
        RETURN;
    END
END;
GO

/* =============================================================================
   TRIGGER 3: Đồng bộ trạng thái tồn kho ghế theo trạng thái vé
   -> Ve.TrangThai = 1 (đã TT)  => ChuyenXe_Ghe.TrangThai = 2 (đã bán)
   -> Ve.TrangThai = 3 (hủy)    => ChuyenXe_Ghe.TrangThai = 0 (trống)
   -> Ve.TrangThai = 0 (chờ TT) => ChuyenXe_Ghe.TrangThai = 1 (giữ chỗ)
   ============================================================================= */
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
           /* Hết vé sống thì trả ghế về trống và xóa luôn chủ giữ cũ — nếu để
              sót MaDatChoGiu, đơn mới giành lại ghế sẽ không được gắn mã. */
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

/* =============================================================================
   TRIGGER 4: Khi thanh toán thành công -> tự chuyển đơn + vé sang "đã thanh toán"
   -> Đảm bảo tính nhất quán kể cả khi có luồng cập nhật ngoài ứng dụng.
   -> Idempotent: chỉ tác động khi trạng thái ĐỔI từ khác 1 sang 1.
   ============================================================================= */
CREATE OR ALTER TRIGGER dbo.TR_ThanhToan_CapNhatDonHang
ON dbo.ThanhToan
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(TrangThai) RETURN;

    -- 1) Cập nhật đơn đặt chỗ
    UPDATE dc
    SET    dc.TrangThai   = 1,
           dc.NgayCapNhat = SYSDATETIME()
    FROM   dbo.DatCho AS dc
    JOIN   inserted AS i ON i.MaDatCho = dc.MaDatCho
    JOIN   deleted  AS d ON d.MaThanhToan = i.MaThanhToan
    WHERE  i.TrangThai = 1
      AND  d.TrangThai <> 1
      AND  dc.TrangThai = 0;          -- không phục hồi đơn đã hủy/hết hạn

    -- 2) Cập nhật vé (trigger 3 sẽ tự đồng bộ sang ChuyenXe_Ghe)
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

/* =============================================================================
   TRIGGER 5: Ghi nhật ký thay đổi vé (audit)
   ============================================================================= */
CREATE OR ALTER TRIGGER dbo.TR_Ve_GhiNhatKy
ON dbo.Ve
AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.NhatKyHeThong (Bang, MaBanGhi, HanhDong, DuLieuCu, DuLieuMoi)
    SELECT 'Ve', CAST(i.MaVe AS VARCHAR(50)), 'INSERT', NULL,
           (SELECT i.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM inserted AS i
    WHERE NOT EXISTS (SELECT 1 FROM deleted);

    INSERT INTO dbo.NhatKyHeThong (Bang, MaBanGhi, HanhDong, DuLieuCu, DuLieuMoi)
    SELECT 'Ve', CAST(i.MaVe AS VARCHAR(50)), 'UPDATE',
           (SELECT d.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
           (SELECT i.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
    FROM inserted AS i
    JOIN deleted AS d ON d.MaVe = i.MaVe;

    INSERT INTO dbo.NhatKyHeThong (Bang, MaBanGhi, HanhDong, DuLieuCu, DuLieuMoi)
    SELECT 'Ve', CAST(d.MaVe AS VARCHAR(50)), 'DELETE',
           (SELECT d.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER), NULL
    FROM deleted AS d
    WHERE NOT EXISTS (SELECT 1 FROM inserted);
END;
GO

/* =============================================================================
   STORED PROCEDURE: Nhả ghế hết hạn giữ chỗ
   Được gọi bởi NhaGheHetHanWorker (chạy mỗi 30 giây).
   Không có nó, khách bỏ ngang bước thanh toán sẽ treo ghế vĩnh viễn.
   ============================================================================= */
CREATE OR ALTER PROCEDURE dbo.sp_NhaGheHetHan
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now DATETIME2(0) = SYSDATETIME();

    /* 1) Hủy các vé "chờ thanh toán" thuộc ghế đã quá hạn giữ.
          Trigger TR_Ve_DongBoTrangThaiGhe sẽ tự đưa ghế về trạng thái Trống. */
    UPDATE v
    SET    v.TrangThai = 3
    FROM   dbo.Ve AS v
    JOIN   dbo.ChuyenXe_Ghe AS g
           ON g.MaChuyen = v.MaChuyen AND g.MaGhe = v.MaGhe
    WHERE  v.TrangThai = 0
      AND  g.TrangThai = 1
      AND  g.HetHanGiu < @now;

    /* 2) Đánh dấu đơn đặt chỗ hết hạn */
    UPDATE dc
    SET    dc.TrangThai   = 3,
           dc.NgayCapNhat = @now
    FROM   dbo.DatCho AS dc
    WHERE  dc.TrangThai = 0
      AND  dc.HetHanThanhToan < @now;

    /* 3) Nhả các ghế "mồ côi" (giữ chỗ nhưng không còn vé sống nào) */
    UPDATE g
    SET    g.TrangThai   = 0,
           g.HetHanGiu   = NULL,
           g.MaDatChoGiu = NULL
    FROM   dbo.ChuyenXe_Ghe AS g
    WHERE  g.TrangThai = 1
      AND  g.HetHanGiu < @now;
END;
GO

PRINT N'=== Tạo lược đồ BusBooking hoàn tất ===';
GO

GO


/* ================= 02_seed.sql ================= */

PRINT N'>>> 02_seed.sql';
GO

/* =============================================================================
   DỮ LIỆU MẪU - chạy sau 01_schema.sql
   Bao gồm:
     - Danh mục: bến xe, tuyến, xe, ghế, khách hàng
     - Chuyến xe cho 7 ngày tới (để tìm kiếm / đặt vé có dữ liệu)
     - Lịch sử 6 tháng: chuyến + vé + thanh toán (để dashboard có số liệu)
   ============================================================================= */
GO
SET NOCOUNT ON;
GO

/* ---------- 1. Bến xe ---------- */
INSERT INTO dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
 (N'SGN', N'Bến xe Miền Đông',     N'TP. Hồ Chí Minh',   N'292 Đinh Bộ Lĩnh, Bình Thạnh'),
 (N'DLT', N'Bến xe Đà Lạt',        N'Lâm Đồng',          N'01 Tô Hiến Thành, TP. Đà Lạt'),
 (N'NTR', N'Bến xe Nha Trang',     N'Khánh Hòa',         N'58/23 Thái Nguyên, Nha Trang'),
 (N'VTU', N'Bến xe Vũng Tàu',      N'Bà Rịa - Vũng Tàu', N'52 Nam Kỳ Khởi Nghĩa'),
 (N'CTH', N'Bến xe Cần Thơ',       N'Cần Thơ',           N'91B Trần Quang Diệu');
GO

/* ---------- 2. Tuyến ---------- */
INSERT INTO dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut) VALUES
 (N'SGN-DLT', N'Sài Gòn - Đà Lạt',    1, 2, 308.0, 420),
 (N'SGN-NTR', N'Sài Gòn - Nha Trang', 1, 3, 435.0, 540),
 (N'SGN-VTU', N'Sài Gòn - Vũng Tàu',  1, 4, 125.0, 150),
 (N'DLT-NTR', N'Đà Lạt - Nha Trang',  2, 3, 140.0, 210),
 (N'SGN-CTH', N'Sài Gòn - Cần Thơ',   1, 5, 170.0, 210);
GO

/* ---------- 3. Xe ---------- */
INSERT INTO dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe) VALUES
 (N'51B-123.45', N'Giường nằm 40 chỗ', 2, 40),
 (N'51B-678.90', N'Limousine 22 chỗ',  1, 22),
 (N'49B-111.22', N'Giường nằm 40 chỗ', 2, 40),
 (N'65B-333.44', N'Giường nằm 34 chỗ', 2, 34);
GO

/* ---------- 4. Sinh ghế cho từng xe ---------- */
;WITH So AS (
    SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
)
INSERT INTO dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT  x.MaXe,
        CONCAT(CASE WHEN s.n <= 20 THEN 'A' ELSE 'B' END,
               RIGHT('0' + CAST(((s.n - 1) % 20) + 1 AS VARCHAR(2)), 2)),
        CASE WHEN x.SoTang = 1 THEN 1 WHEN s.n <= 20 THEN 1 ELSE 2 END,
        s.n,
        CASE WHEN ((s.n - 1) % 20) + 1 <= 4 THEN 2 ELSE 1 END   -- 4 ghế VIP mỗi tầng
FROM dbo.Xe AS x
CROSS JOIN So AS s
WHERE s.n <= x.SoGhe;
GO

/* ---------- 5. Khách hàng ---------- */
INSERT INTO dbo.KhachHang (HoTen, SoDienThoai, Email, DiaChi) VALUES
 (N'Nguyễn Văn An',   N'0901234567', N'an.nguyen@example.com',   N'Quận 1, TP.HCM'),
 (N'Trần Thị Bình',   N'0912345678', N'binh.tran@example.com',   N'Quận 3, TP.HCM'),
 (N'Lê Hoàng Cường',  N'0987654321', N'cuong.le@example.com',    N'TP. Đà Lạt'),
 (N'Phạm Thu Hà',     N'0905556667', N'ha.pham@example.com',     N'TP. Nha Trang'),
 (N'Võ Minh Khoa',    N'0938111222', N'khoa.vo@example.com',     N'TP. Vũng Tàu'),
 (N'Đặng Thị Lan',    N'0977333444', N'lan.dang@example.com',    N'TP. Cần Thơ');
GO

/* ---------- 6. Chuyến xe cho 7 NGÀY TỚI ----------
   Trigger TR_ChuyenXe_SinhGhe tự sinh sơ đồ ghế cho từng chuyến.        */
DECLARE @d INT = 0;
DECLARE @ngay DATE;
DECLARE @goc DATETIME2(0);

WHILE @d <= 6
BEGIN
    SET @ngay = DATEADD(DAY, @d, CAST(GETDATE() AS DATE));
    SET @goc  = CAST(@ngay AS DATETIME2(0));

    INSERT INTO dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
    VALUES
      (1, 1, @ngay, N'07:00', DATEADD(MINUTE, 420, DATEADD(HOUR,  7, @goc)), 290000, 1),
      (1, 3, @ngay, N'13:30', DATEADD(MINUTE, 420, DATEADD(HOUR, 13, @goc)), 310000, 1),
      (1, 2, @ngay, N'22:00', DATEADD(MINUTE, 420, DATEADD(HOUR, 22, @goc)), 350000, 1),
      (2, 2, @ngay, N'08:00', DATEADD(MINUTE, 540, DATEADD(HOUR,  8, @goc)), 420000, 1),
      (2, 4, @ngay, N'20:30', DATEADD(MINUTE, 540, DATEADD(HOUR, 20, @goc)), 390000, 1),
      (3, 2, @ngay, N'15:00', DATEADD(MINUTE, 150, DATEADD(HOUR, 15, @goc)), 180000, 1),
      (4, 1, @ngay, N'06:30', DATEADD(MINUTE, 210, DATEADD(HOUR,  6, @goc)), 250000, 1),
      (5, 4, @ngay, N'09:00', DATEADD(MINUTE, 210, DATEADD(HOUR,  9, @goc)), 220000, 1);

    SET @d += 1;
END;
GO

/* ---------- 7. LỊCH SỬ 6 THÁNG ----------
   Tạo chuyến trong quá khứ để dashboard có doanh thu theo tháng.          */
DECLARE @h INT = 180;
DECLARE @ngayCu DATE;

WHILE @h >= 1
BEGIN
    IF @h % 4 = 0
    BEGIN
        SET @ngayCu = DATEADD(DAY, -@h, CAST(GETDATE() AS DATE));

        INSERT INTO dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
        VALUES
          (1, 1, @ngayCu, N'07:00', DATEADD(MINUTE, 420, CAST(@ngayCu AS DATETIME2)), 270000, 3),
          (2, 2, @ngayCu, N'08:00', DATEADD(MINUTE, 540, CAST(@ngayCu AS DATETIME2)), 400000, 3),
          (3, 2, @ngayCu, N'15:00', DATEADD(MINUTE, 150, CAST(@ngayCu AS DATETIME2)), 170000, 3);
    END
    SET @h -= 1;
END;
GO

/* ---------- 8. Bán vé cho các chuyến đã chạy ----------
   Mỗi chuyến bán 35% - 85% số ghế, gom 2 vé / đơn.                       */
;WITH Nguon AS (
    SELECT  g.MaChuyenGhe, g.MaChuyen, g.MaGhe, g.GiaVe,
            ROW_NUMBER() OVER (PARTITION BY g.MaChuyen
                               ORDER BY CHECKSUM(NEWID(), g.MaGhe)) AS rn,
            COUNT(*) OVER (PARTITION BY g.MaChuyen) AS TongGhe,
            -- tỉ lệ bán cố định theo từng chuyến (35% - 85%)
            0.35 + 0.50 * (ABS(CHECKSUM(g.MaChuyen)) % 100) / 100.0 AS TiLe
    FROM    dbo.ChuyenXe_Ghe AS g
    JOIN    dbo.ChuyenXe AS c ON c.MaChuyen = g.MaChuyen
    WHERE   c.NgayDi < CAST(GETDATE() AS DATE)
),
BanDuoc AS (
    SELECT  *, (rn - 1) / 2 AS LoDon
    FROM    Nguon
    WHERE   rn <= CAST(TongGhe * TiLe AS INT)
)
SELECT * INTO #Ban FROM BanDuoc;
GO

INSERT INTO dbo.DatCho (MaCode, MaKhachHang, MaChuyen, SoLuongVe, TongTien,
                        TrangThai, HetHanThanhToan, NgayTao)
SELECT  'HD' + CAST(b.MaChuyen AS VARCHAR(8)) + '-' + CAST(b.LoDon AS VARCHAR(4)),
        1 + ABS(CHECKSUM(NEWID())) % 6,
        b.MaChuyen,
        COUNT(*),
        SUM(b.GiaVe),
        1,
        NULL,
        DATEADD(HOUR, 9, CAST(c.NgayDi AS DATETIME2))    -- đặt vé trước ngày đi
FROM    #Ban AS b
JOIN    dbo.ChuyenXe AS c ON c.MaChuyen = b.MaChuyen
GROUP BY b.MaChuyen, b.LoDon, c.NgayDi;
GO

INSERT INTO dbo.Ve (MaDatCho, MaChuyen, MaGhe, MaKhachHang,
                    TenHanhKhach, SdtHanhKhach, GiaVe, TrangThai, NgayTao)
SELECT  dc.MaDatCho, b.MaChuyen, b.MaGhe, dc.MaKhachHang,
        kh.HoTen, kh.SoDienThoai, b.GiaVe, 1, dc.NgayTao
FROM    #Ban AS b
JOIN    dbo.DatCho AS dc
        ON dc.MaCode = 'HD' + CAST(b.MaChuyen AS VARCHAR(8)) + '-' + CAST(b.LoDon AS VARCHAR(4))
JOIN    dbo.KhachHang AS kh ON kh.MaKhachHang = dc.MaKhachHang;
GO

INSERT INTO dbo.ThanhToan (MaDatCho, PhuongThuc, SoTien, MaGiaoDich,
                           MaNganHang, TrangThai, MaPhanHoi, ThongDiep,
                           ThoiGianTao, ThoiGianTT)
SELECT  dc.MaDatCho, 'VNPAY', dc.TongTien,
        'HIST' + CAST(dc.MaDatCho AS VARCHAR(20)),
        'NCB', 1, '00', N'Giao dịch thành công',
        DATEADD(MINUTE, -6, dc.NgayTao), dc.NgayTao
FROM    dbo.DatCho AS dc
WHERE   dc.MaCode LIKE 'HD%';
GO

DROP TABLE IF EXISTS #Ban;
GO

/* ---------- 9. Chốt trạng thái chuyến đã chạy ---------- */
UPDATE dbo.ChuyenXe
SET    TrangThai = 3
WHERE  NgayDi < CAST(GETDATE() AS DATE);
GO

/* ---------- 10. Kiểm tra ---------- */
SELECT 'BenXe' AS Bang, COUNT(*) AS SoDong FROM dbo.BenXe
UNION ALL SELECT 'TuyenXe',      COUNT(*) FROM dbo.TuyenXe
UNION ALL SELECT 'Xe',           COUNT(*) FROM dbo.Xe
UNION ALL SELECT 'Ghe',          COUNT(*) FROM dbo.Ghe
UNION ALL SELECT 'KhachHang',    COUNT(*) FROM dbo.KhachHang
UNION ALL SELECT 'ChuyenXe',     COUNT(*) FROM dbo.ChuyenXe
UNION ALL SELECT 'ChuyenXe_Ghe', COUNT(*) FROM dbo.ChuyenXe_Ghe
UNION ALL SELECT 'DatCho',       COUNT(*) FROM dbo.DatCho
UNION ALL SELECT 'Ve',           COUNT(*) FROM dbo.Ve
UNION ALL SELECT 'ThanhToan',    COUNT(*) FROM dbo.ThanhToan;
GO

GO


/* ================= 03_nhaxe.sql ================= */

PRINT N'>>> 03_nhaxe.sql';
GO

/* =============================================================================
   BỔ SUNG: bảng NHÀ XE (đơn vị vận hành)
   -----------------------------------------------------------------------------
   Trước đây chỉ có Xe (phương tiện). Thực tế khách chọn theo NHÀ XE
   (thương hiệu, đánh giá, ảnh xe) chứ không chọn theo biển số.
   Chạy sau 01_schema.sql và 02_seed.sql.
   ============================================================================= */
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'dbo.NhaXe', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.NhaXe
    (
        MaNhaXe     INT IDENTITY(1,1) NOT NULL,
        MaCode      VARCHAR(20)       NOT NULL,      -- PN, HV, CN, DB
        TenNhaXe    NVARCHAR(100)     NOT NULL,
        MoTa        NVARCHAR(255)     NULL,
        MauLogo     VARCHAR(7)        NOT NULL CONSTRAINT DF_NhaXe_MauLogo DEFAULT ('#0f2c4d'),
        AnhUrl      VARCHAR(200)      NULL,          -- ảnh nội thất xe, /images/nhaxe/...
        DiemDanhGia DECIMAL(2,1)      NOT NULL CONSTRAINT DF_NhaXe_Diem DEFAULT (4.5),
        SoDanhGia   INT               NOT NULL CONSTRAINT DF_NhaXe_SoDanhGia DEFAULT (0),
        TrangThai   TINYINT           NOT NULL CONSTRAINT DF_NhaXe_TrangThai DEFAULT (1),

        CONSTRAINT PK_NhaXe PRIMARY KEY CLUSTERED (MaNhaXe),
        CONSTRAINT UQ_NhaXe_MaCode UNIQUE (MaCode),
        CONSTRAINT CK_NhaXe_Diem CHECK (DiemDanhGia BETWEEN 0 AND 5)
    );
END;
GO

IF COL_LENGTH('dbo.Xe', 'MaNhaXe') IS NULL
BEGIN
    ALTER TABLE dbo.Xe ADD MaNhaXe INT NULL;
    ALTER TABLE dbo.Xe ADD CONSTRAINT FK_Xe_NhaXe
        FOREIGN KEY (MaNhaXe) REFERENCES dbo.NhaXe (MaNhaXe);
END;
GO

/* ---------- Nhà xe mẫu (thương hiệu hư cấu, tránh dùng tên thật) ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe)
BEGIN
    INSERT INTO dbo.NhaXe (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia) VALUES
     (N'PN', N'Phương Nam Express',  N'Giường nằm cao cấp tuyến miền Tây và Đà Lạt',
      N'#C0392B', N'/images/nhaxe/phuong-nam-800.webp', 4.7, 3529),
     (N'HV', N'Hải Vân Limousine',   N'Limousine phòng đôi, đưa đón tận nơi',
      N'#1A5490', N'/images/nhaxe/hai-van-800.webp',    4.9, 2160),
     (N'CN', N'Cao Nguyên Travel',   N'Xe giường nằm 34 chỗ, chạy tuyến đèo',
      N'#0F766E', N'/images/nhaxe/cao-nguyen-800.webp', 4.5, 1284),
     (N'DB', N'Đồng Bằng Lines',     N'Xe 2 tầng, giá tiết kiệm',
      N'#B45309', N'/images/nhaxe/dong-bang-800.webp',  4.3, 876);
END;
GO

/* ---------- Gán nhà xe cho 4 xe hiện có ---------- */
UPDATE x SET x.MaNhaXe = n.MaNhaXe
FROM dbo.Xe AS x
JOIN dbo.NhaXe AS n
     ON n.MaCode = CASE x.BienSo
                       WHEN N'51B-123.45' THEN 'PN'
                       WHEN N'51B-678.90' THEN 'HV'
                       WHEN N'49B-111.22' THEN 'CN'
                       ELSE 'DB'
                   END
WHERE x.MaNhaXe IS NULL;
GO

SELECT n.MaCode, n.TenNhaXe, n.DiemDanhGia, COUNT(x.MaXe) AS SoXe
FROM dbo.NhaXe AS n
LEFT JOIN dbo.Xe AS x ON x.MaNhaXe = n.MaNhaXe
GROUP BY n.MaCode, n.TenNhaXe, n.DiemDanhGia
ORDER BY n.MaCode;
GO

GO


/* ================= 04_mo_rong.sql ================= */

PRINT N'>>> 04_mo_rong.sql';
GO

/* =============================================================================
   MỞ RỘNG DỮ LIỆU — thêm bến, tuyến, nhà xe, xe và nhiều khung giờ chạy/ngày
   -----------------------------------------------------------------------------
   Số liệu tuyến (km, thời gian, giá) tham chiếu trang tuyến của vexere.com:
     Sài Gòn – Đà Lạt        318 km · 6.9 giờ · vé 189k–550k
     Sài Gòn – Nha Trang     408 km · 8.0 giờ · vé 249k–675k
     Sài Gòn – Vũng Tàu      122 km · 2.8 giờ
     Hà Nội  – Sa Pa         340 km · 5.6 giờ · vé 250k–600k
     Sài Gòn – Buôn Ma Thuột 354 km · 8.1 giờ · vé 250k–520k
     Hà Nội  – Hải Phòng      83 km · 2.5 giờ · vé 130k–250k
   Tên nhà xe là hư cấu để tránh dùng thương hiệu thật.
   Chạy sau 01_schema.sql, 02_seed.sql, 03_nhaxe.sql. Chạy lại nhiều lần được.
   ============================================================================= */
GO
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO

/* ---------------------------- 1. BẾN XE MỚI ---------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'HAN')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('HAN', N'Bến xe Mỹ Đình', N'Hà Nội', N'20 Phạm Hùng, Nam Từ Liêm, Hà Nội');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'SPA')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('SPA', N'Bến xe Sa Pa', N'Lào Cai', N'TT. Sa Pa, Lào Cai');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'BMT')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('BMT', N'Bến xe Buôn Ma Thuột', N'Đắk Lắk', N'71 Nguyễn Tất Thành, Buôn Ma Thuột');

IF NOT EXISTS (SELECT 1 FROM dbo.BenXe WHERE MaCode = 'HPH')
    INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi) VALUES
     ('HPH', N'Bến xe Tam Bạc', N'Hải Phòng', N'1 Hồng Bàng, Hải Phòng');
GO

/* ---------------------------- 2. TUYẾN MỚI ----------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'HAN-SPA')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'HAN-SPA', N'Hà Nội - Sa Pa',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HAN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'SPA'),
           340.0, 336;

IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'SGN-BMT')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'SGN-BMT', N'Sài Gòn - Buôn Ma Thuột',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'SGN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'BMT'),
           354.0, 486;

IF NOT EXISTS (SELECT 1 FROM dbo.TuyenXe WHERE MaCode = 'HAN-HPH')
    INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut)
    SELECT 'HAN-HPH', N'Hà Nội - Hải Phòng',
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HAN'),
           (SELECT MaBen FROM dbo.BenXe WHERE MaCode = 'HPH'),
           83.0, 150;
GO

/* --------------------------- 3. NHÀ XE MỚI ----------------------------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe WHERE MaCode = 'TL')
    INSERT dbo.NhaXe (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia) VALUES
     ('TL',  N'Thăng Long Express', N'Giường nằm và limousine tuyến phía Bắc',
      N'#7C3AED', N'/images/nhaxe/thang-long-800.webp', 4.6, 2874),
     ('TNG', N'Tây Nguyên Travel',  N'Chuyên tuyến Tây Nguyên, xe giường nằm mới',
      N'#BE123C', N'/images/nhaxe/tay-nguyen-800.webp', 4.4, 1163),
     ('DBL', N'Đông Bắc Lines',     N'Xe ghế ngồi và limousine tuyến Hải Phòng',
      N'#0369A1', N'/images/nhaxe/dong-bac-800.webp',   4.5, 1902),
     ('HHL', N'Hồng Hà Limousine',  N'Limousine 9 chỗ cao cấp, đưa đón tận nơi',
      N'#4D7C0F', N'/images/nhaxe/hong-ha-800.webp',    4.8, 742);

/* Mỗi nhà xe một ảnh riêng - tránh 2 nhà xe khác nhau hiện cùng một tấm ảnh
   trong kết quả tìm kiếm. */
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/thang-long-800.webp' WHERE MaCode = 'TL';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/tay-nguyen-800.webp' WHERE MaCode = 'TNG';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/dong-bac-800.webp'   WHERE MaCode = 'DBL';
UPDATE dbo.NhaXe SET AnhUrl = N'/images/nhaxe/hong-ha-800.webp'    WHERE MaCode = 'HHL';
GO

/* ----------------------------- 4. XE MỚI ------------------------------- */
CREATE TABLE #xe
(
    BienSo     VARCHAR(20),
    LoaiXe     NVARCHAR(50),
    SoTang     TINYINT,
    SoGhe      SMALLINT,
    VipMoiTang SMALLINT,
    MaNhaXe    VARCHAR(20)
);

INSERT #xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, MaNhaXe) VALUES
 ('29B-100.01', N'Giường nằm 40 chỗ',  2, 40, 4, 'TL'),
 ('29B-100.02', N'Limousine 22 chỗ',   1, 22, 6, 'TL'),
 ('29B-100.03', N'Ghế ngồi 45 chỗ',    1, 45, 6, 'TL'),
 ('47B-200.01', N'Giường nằm 34 chỗ',  2, 34, 4, 'TNG'),
 ('47B-200.02', N'Giường nằm 40 chỗ',  2, 40, 4, 'TNG'),
 ('47B-200.03', N'Limousine 9 chỗ',    1,  9, 9, 'TNG'),
 ('15B-300.01', N'Limousine 22 chỗ',   1, 22, 6, 'DBL'),
 ('15B-300.02', N'Ghế ngồi 45 chỗ',    1, 45, 6, 'DBL'),
 ('15B-300.03', N'Giường nằm 34 chỗ',  2, 34, 4, 'DBL'),
 ('29B-400.01', N'Limousine 9 chỗ',    1,  9, 9, 'HHL'),
 ('29B-400.02', N'Giường nằm 40 chỗ',  2, 40, 4, 'HHL');

INSERT dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe, TrangThai, MaNhaXe)
SELECT x.BienSo, x.LoaiXe, x.SoTang, x.SoGhe, 1, n.MaNhaXe
FROM #xe AS x
JOIN dbo.NhaXe AS n ON n.MaCode = x.MaNhaXe
WHERE NOT EXISTS (SELECT 1 FROM dbo.Xe AS e WHERE e.BienSo = x.BienSo);
GO

/* ------------------- 5. SINH SƠ ĐỒ GHẾ CHO XE MỚI --------------------- */
/* Cùng quy ước với seed cũ: tầng 1 = A, tầng 2 = B; mỗi tầng VipMoiTang ghế
   đầu là VIP (LoaiGhe = 2) -> giá bán cao hơn 20% theo trigger. */
;WITH so AS (
    SELECT TOP (50) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
),
g AS (
    SELECT x.MaXe, x.SoTang, x.SoGhe, b.VipMoiTang, d.Tang, s.n AS ViTri
    FROM dbo.Xe AS x
    JOIN #xe AS b ON b.BienSo = x.BienSo
    JOIN (SELECT 1 AS Tang UNION ALL SELECT 2) AS d ON d.Tang <= x.SoTang
    JOIN so AS s ON s.n <= x.SoGhe / x.SoTang
)
INSERT dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT g.MaXe,
       CONCAT(CHAR(64 + g.Tang), RIGHT('0' + CAST(g.ViTri AS VARCHAR(3)), 2)),
       g.Tang, g.ViTri,
       CASE WHEN g.ViTri <= g.VipMoiTang THEN 2 ELSE 1 END
FROM g
WHERE NOT EXISTS (SELECT 1 FROM dbo.Ghe AS gg WHERE gg.MaXe = g.MaXe);
GO

/* --------------------- 6. LỊCH CHẠY CỐ ĐỊNH THEO TUYẾN ------------------ */
CREATE TABLE #lich
(
    MaTuyenCode VARCHAR(20),
    Gio         TIME(0),
    BienSo      VARCHAR(20),
    Gia         DECIMAL(18,0)
);

INSERT #lich (MaTuyenCode, Gio, BienSo, Gia) VALUES
 -- Sài Gòn – Đà Lạt (318 km)
 ('SGN-DLT', '06:00', '51B-123.45', 290000),
 ('SGN-DLT', '08:00', '49B-111.22', 300000),
 ('SGN-DLT', '10:00', '51B-678.90', 420000),
 ('SGN-DLT', '13:00', '51B-123.45', 290000),
 ('SGN-DLT', '16:00', '49B-111.22', 300000),
 ('SGN-DLT', '20:00', '51B-123.45', 310000),
 ('SGN-DLT', '22:00', '51B-678.90', 420000),
 ('SGN-DLT', '23:00', '65B-333.44', 290000),
 -- Sài Gòn – Nha Trang (408 km)
 ('SGN-NTR', '07:00', '49B-111.22', 350000),
 ('SGN-NTR', '09:00', '29B-100.02', 480000),
 ('SGN-NTR', '20:00', '49B-111.22', 360000),
 ('SGN-NTR', '22:00', '29B-100.02', 480000),
 ('SGN-NTR', '23:30', '51B-123.45', 350000),
 -- Sài Gòn – Vũng Tàu (122 km, chạy dày)
 ('SGN-VTU', '06:00', '51B-678.90', 180000),
 ('SGN-VTU', '08:00', '15B-300.01', 250000),
 ('SGN-VTU', '10:00', '51B-678.90', 180000),
 ('SGN-VTU', '13:00', '15B-300.01', 250000),
 ('SGN-VTU', '15:00', '51B-678.90', 180000),
 ('SGN-VTU', '17:00', '29B-400.01', 260000),
 ('SGN-VTU', '18:30', '15B-300.02', 160000),
 -- Sài Gòn – Cần Thơ (170 km)
 ('SGN-CTH', '06:00', '65B-333.44', 220000),
 ('SGN-CTH', '09:00', '47B-200.01', 230000),
 ('SGN-CTH', '14:00', '65B-333.44', 220000),
 ('SGN-CTH', '20:00', '47B-200.01', 240000),
 -- Đà Lạt – Nha Trang (140 km)
 ('DLT-NTR', '07:30', '65B-333.44', 200000),
 ('DLT-NTR', '13:00', '47B-200.02', 210000),
 -- Hà Nội – Sa Pa (340 km)
 ('HAN-SPA', '07:00', '29B-100.01', 350000),
 ('HAN-SPA', '22:00', '29B-100.03', 300000),
 ('HAN-SPA', '23:00', '29B-100.01', 380000),
 ('HAN-SPA', '23:30', '29B-400.02', 360000),
 -- Sài Gòn – Buôn Ma Thuột (354 km)
 ('SGN-BMT', '07:00', '47B-200.02', 320000),
 ('SGN-BMT', '20:00', '47B-200.01', 330000),
 ('SGN-BMT', '22:00', '47B-200.03', 520000),
 ('SGN-BMT', '23:00', '47B-200.02', 320000),
 -- Hà Nội – Hải Phòng (83 km, chạy dày)
 ('HAN-HPH', '06:00', '15B-300.02', 150000),
 ('HAN-HPH', '08:00', '15B-300.01', 200000),
 ('HAN-HPH', '10:00', '29B-100.03', 140000),
 ('HAN-HPH', '14:00', '15B-300.02', 150000),
 ('HAN-HPH', '16:00', '15B-300.01', 200000),
 ('HAN-HPH', '18:00', '29B-100.03', 140000),
 ('HAN-HPH', '19:30', '15B-300.03', 160000);
GO

/* ------------------------- 7. SINH CHUYẾN 21 NGÀY ---------------------- */
DECLARE @batDau DATE = CAST(GETDATE() AS DATE);
DECLARE @soNgay INT  = 21;

;WITH ngay AS (
    SELECT TOP (@soNgay) DATEADD(DAY, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1, @batDau) AS Ngay
    FROM sys.all_objects
)
INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT t.MaTuyen,
       x.MaXe,
       n.Ngay,
       l.Gio,
       DATEADD(MINUTE, t.ThoiGianPhut,
               DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), l.Gio), CAST(n.Ngay AS DATETIME2(0)))),
       l.Gia,
       1
FROM #lich AS l
JOIN dbo.TuyenXe AS t ON t.MaCode = l.MaTuyenCode
JOIN dbo.Xe AS x      ON x.BienSo = l.BienSo
CROSS JOIN ngay AS n
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.ChuyenXe AS c
    WHERE c.MaTuyen = t.MaTuyen
      AND c.NgayDi = n.Ngay
      AND c.GioKhoiHanh = l.Gio
);
GO

DROP TABLE IF EXISTS #lich;
GO
DROP TABLE IF EXISTS #xe;
GO

/* --------------------------- 8. KIỂM TRA ------------------------------- */
SELECT COUNT(*) AS TongChuyen,
       MIN(NgayDi) AS TuNgay,
       MAX(NgayDi) AS DenNgay,
       (SELECT COUNT(*) FROM dbo.ChuyenXe_Ghe) AS TongGhe
FROM dbo.ChuyenXe;

SELECT t.MaCode, t.TenTuyen, COUNT(c.MaChuyen) AS SoChuyen
FROM dbo.TuyenXe AS t
LEFT JOIN dbo.ChuyenXe AS c ON c.MaTuyen = t.MaTuyen
GROUP BY t.MaCode, t.TenTuyen
ORDER BY SoChuyen DESC;
GO

GO


/* ================= 05_them_tuyen.sql ================= */

PRINT N'>>> 05_them_tuyen.sql';
GO

/* =============================================================================
   05_them_tuyen.sql — Mở rộng mạng tuyến theo dữ liệu công khai của Vexere
   -----------------------------------------------------------------------------
   Nguồn tham chiếu giá: trang chủ vexere.com (mục "Tuyến đường phổ biến"):
       Hà Nội - Sa Pa      từ 250.000đ   (đã có trong seed cũ)
       Hà Nội - Hải Phòng  từ 130.000đ   (đã có trong seed cũ)
       Sài Gòn - Đà Lạt    từ 189.000đ   (đã có trong seed cũ)
       Sài Gòn - Nha Trang từ 200.000đ   (đã có trong seed cũ)
   Các tuyến mới dưới đây là hành lang liên tỉnh có thật; khoảng cách/thời gian
   là số liệu địa lý phổ thông, giá niêm yết lấy theo mặt bằng của 4 tuyến trên.

   Nguyên tắc:
   - Chỉ thêm bến / tuyến / chuyến. KHÔNG thêm nhà xe mới để không phải gán
     điểm đánh giá giả cho thương hiệu thật.
   - Dùng lại Xe sẵn có (mỗi xe chạy được nhiều tuyến).
   - Ghế của từng chuyến do trigger TR_ChuyenXe_SinhGhe tự sinh.
   - Chạy lại nhiều lần không nhân đôi dữ liệu (NOT EXISTS ở cả 3 bước).
   ============================================================================= */
GO
SET NOCOUNT ON;
/* Bảng có filtered index / computed column yêu cầu 2 option này khi INSERT */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ------------------------------------------------------------------ 1. BẾN XE */
INSERT dbo.BenXe (MaCode, TenBen, TinhThanh, DiaChi)
SELECT v.MaCode, v.TenBen, v.TinhThanh, v.DiaChi
FROM (VALUES
    ('DAD', N'Bến xe Đà Nẵng',      N'Đà Nẵng',        N'201 Tôn Đức Thắng, Liên Chiểu'),
    ('HUE', N'Bến xe Phía Nam Huế', N'Huế',            N'08 Hồ Đắc Di, An Cựu'),
    ('PTH', N'Bến xe Phan Thiết',   N'Bình Thuận',     N'01 Võ Văn Kiệt, Phan Thiết'),
    ('UIH', N'Bến xe Quy Nhơn',     N'Bình Định',      N'71 Tây Sơn, Quy Nhơn'),
    ('VII', N'Bến xe Vinh',         N'Nghệ An',        N'01 Lê Nin, TP. Vinh'),
    ('THO', N'Bến xe Thanh Hóa',    N'Thanh Hóa',      N'Đại lộ Lê Lợi, TP. Thanh Hóa'),
    ('HLG', N'Bến xe Bãi Cháy',     N'Quảng Ninh',     N'Bãi Cháy, TP. Hạ Long'),
    ('NBI', N'Bến xe Ninh Bình',    N'Ninh Bình',      N'01 Trần Hưng Đạo, TP. Ninh Bình'),
    ('RAG', N'Bến xe Rạch Giá',     N'Kiên Giang',     N'01 Nguyễn Trung Trực, Rạch Giá'),
    ('TNI', N'Bến xe Tây Ninh',     N'Tây Ninh',       N'01 Trưng Nữ Vương, TP. Tây Ninh')
) AS v(MaCode, TenBen, TinhThanh, DiaChi)
WHERE NOT EXISTS (SELECT 1 FROM dbo.BenXe AS b WHERE b.MaCode = v.MaCode);
GO

/* ------------------------------------------------------------------ 2. TUYẾN XE */
INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut, TrangThai)
SELECT v.MaCode, v.TenTuyen, bd.MaBen, bn.MaBen, v.Km, v.Phut, 1
FROM (VALUES
    ('SGN-DAD', N'Sài Gòn - Đà Nẵng',    'SGN', 'DAD', 960, 1080),
    ('SGN-PTH', N'Sài Gòn - Phan Thiết', 'SGN', 'PTH', 200,  240),
    ('SGN-UIH', N'Sài Gòn - Quy Nhơn',   'SGN', 'UIH', 670,  780),
    ('SGN-RAG', N'Sài Gòn - Rạch Giá',   'SGN', 'RAG', 250,  330),
    ('SGN-TNI', N'Sài Gòn - Tây Ninh',   'SGN', 'TNI', 100,  120),
    ('HAN-DAD', N'Hà Nội - Đà Nẵng',     'HAN', 'DAD', 770,  900),
    ('HAN-VII', N'Hà Nội - Vinh',        'HAN', 'VII', 300,  330),
    ('HAN-THO', N'Hà Nội - Thanh Hóa',   'HAN', 'THO', 160,  210),
    ('HAN-HLG', N'Hà Nội - Hạ Long',     'HAN', 'HLG', 160,  180),
    ('HAN-NBI', N'Hà Nội - Ninh Bình',   'HAN', 'NBI', 100,  120),
    ('DAD-HUE', N'Đà Nẵng - Huế',        'DAD', 'HUE', 110,  150)
) AS v(MaCode, TenTuyen, MaDi, MaDen, Km, Phut)
JOIN dbo.BenXe AS bd ON bd.MaCode = v.MaDi
JOIN dbo.BenXe AS bn ON bn.MaCode = v.MaDen
WHERE NOT EXISTS (SELECT 1 FROM dbo.TuyenXe AS t WHERE t.MaCode = v.MaCode);
GO

/* ------------------------------------------------------------------ 3. CHUYẾN XE
   Mỗi dòng = một khung giờ cố định chạy hằng ngày trong @soNgay ngày tới.
   MaXe chọn theo loại tuyến: đường dài -> giường nằm, ngắn -> limousine/ghế ngồi.
   -------------------------------------------------------------------------- */
DECLARE @batDau DATE = CAST(GETDATE() AS DATE);
DECLARE @soNgay INT  = 21;

IF OBJECT_ID('tempdb..#lich') IS NOT NULL DROP TABLE #lich;
CREATE TABLE #lich (TuyenCode VARCHAR(12), MaXe INT, Gio TIME, Gia DECIMAL(18,0));

INSERT #lich (TuyenCode, MaXe, Gio, Gia) VALUES
    -- Sài Gòn -> Đà Nẵng (18h): giường nằm
    ('SGN-DAD',  1, '06:00', 550000),
    ('SGN-DAD', 15, '19:00', 520000),
    -- Sài Gòn -> Phan Thiết (4h)
    ('SGN-PTH',  2, '07:30', 190000),
    ('SGN-PTH',  3, '13:00', 170000),
    -- Sài Gòn -> Quy Nhơn (13h)
    ('SGN-UIH',  1, '18:00', 450000),
    -- Sài Gòn -> Rạch Giá (5h30)
    ('SGN-RAG',  4, '08:00', 250000),
    ('SGN-RAG', 12, '15:00', 220000),
    -- Sài Gòn -> Tây Ninh (2h)
    ('SGN-TNI',  6, '06:30', 110000),
    ('SGN-TNI',  6, '16:30', 110000),
    -- Hà Nội -> Đà Nẵng (15h)
    ('HAN-DAD',  5, '18:00', 450000),
    ('HAN-DAD', 15, '08:00', 480000),
    -- Hà Nội -> Vinh (5h30)
    ('HAN-VII',  8, '07:00', 280000),
    ('HAN-VII', 13, '21:00', 260000),
    -- Hà Nội -> Thanh Hóa (3h30)
    ('HAN-THO',  7, '06:00', 150000),
    ('HAN-THO',  7, '15:00', 150000),
    -- Hà Nội -> Hạ Long (3h)
    ('HAN-HLG', 11, '07:00', 200000),
    ('HAN-HLG', 11, '17:00', 200000),
    -- Hà Nội -> Ninh Bình (2h)
    ('HAN-NBI',  6, '08:00', 120000),
    ('HAN-NBI',  6, '13:00', 120000),
    -- Đà Nẵng -> Huế (2h30)
    ('DAD-HUE',  2, '07:00', 120000),
    ('DAD-HUE',  2, '13:00', 120000),
    ('DAD-HUE',  2, '17:00', 120000);

/* Không đặt GO ở đây: @soNgay là biến batch, qua GO sẽ mất. */
;WITH ngay AS (
    SELECT TOP (@soNgay) DATEADD(DAY, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1, @batDau) AS Ngay
    FROM sys.all_objects
)
INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT t.MaTuyen,
       l.MaXe,
       n.Ngay,
       l.Gio,
       DATEADD(MINUTE, t.ThoiGianPhut,
               DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), l.Gio),
                       CAST(n.Ngay AS DATETIME2(0)))),
       l.Gia,
       1
FROM #lich AS l
JOIN dbo.TuyenXe AS t ON t.MaCode = l.TuyenCode
CROSS JOIN ngay AS n
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ChuyenXe AS c
    WHERE c.MaTuyen = t.MaTuyen
      AND c.NgayDi = n.Ngay
      AND c.GioKhoiHanh = l.Gio
      AND c.MaXe = l.MaXe
);
GO

DROP TABLE IF EXISTS #lich;
GO

/* ------------------------------------------------------------------ 4. KIỂM TRA */
SELECT COUNT(*) AS TongChuyen,
       MIN(NgayDi) AS TuNgay,
       MAX(NgayDi) AS DenNgay,
       (SELECT COUNT(*) FROM dbo.ChuyenXe_Ghe) AS TongGhe
FROM dbo.ChuyenXe;

SELECT t.MaCode, t.TenTuyen, COUNT(c.MaChuyen) AS SoChuyen
FROM dbo.TuyenXe AS t
LEFT JOIN dbo.ChuyenXe AS c ON c.MaTuyen = t.MaTuyen
GROUP BY t.MaCode, t.TenTuyen
ORDER BY SoChuyen DESC;
GO

GO


/* ================= 06_tuyen_chieu_ve.sql ================= */

PRINT N'>>> 06_tuyen_chieu_ve.sql';
GO

/* =============================================================================
   06_tuyen_chieu_ve.sql — Sinh chiều ngược cho mọi tuyến chưa có chiều về
   -----------------------------------------------------------------------------
   Vì sao cần: bảng TuyenXe là CÓ HƯỚNG. "Sài Gòn - Đà Lạt" và "Đà Lạt - Sài Gòn"
   là hai dòng khác nhau. Trước file này mọi tuyến chỉ có một chiều nên tìm chiều
   về luôn ra 0 chuyến.

   Cách làm:
   1. Với mỗi tuyến chưa có chiều ngược -> tạo tuyến đảo (đảo bến đi/bến đến,
      đảo tên "A - B" thành "B - A", giữ nguyên km và số phút).
   2. Nhân bản lịch chạy: mỗi chuyến chiều đi (từ hôm nay trở đi) sinh một chuyến
      chiều về cùng ngày, cùng xe, cùng giá; giờ khởi hành đẩy lùi 90 phút để
      không trùng khít giờ với chiều đi.
   3. Ghế do trigger TR_ChuyenXe_SinhGhe tự sinh.

   Chạy lại nhiều lần không nhân đôi (NOT EXISTS ở cả 2 bước).
   ============================================================================= */
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ------------------------------------------- 1. TUYẾN CHIỀU NGƯỢC */
IF OBJECT_ID('tempdb..#tuyenMoi') IS NOT NULL DROP TABLE #tuyenMoi;

SELECT bn.MaCode + '-' + bd.MaCode AS MaCode,   -- mã ĐẢO: bến đến đứng trước
       SUBSTRING(t.TenTuyen, CHARINDEX(' - ', t.TenTuyen) + 3, 200)
           + ' - ' + LEFT(t.TenTuyen, CHARINDEX(' - ', t.TenTuyen) - 1) AS TenTuyen,
       t.MaBenDen AS MaBenDi,
       t.MaBenDi  AS MaBenDen,
       t.KhoangCachKm,
       t.ThoiGianPhut
INTO #tuyenMoi
FROM dbo.TuyenXe AS t
JOIN dbo.BenXe  AS bd ON bd.MaBen = t.MaBenDi
JOIN dbo.BenXe  AS bn ON bn.MaBen = t.MaBenDen
WHERE CHARINDEX(' - ', t.TenTuyen) > 0
  AND NOT EXISTS (
        SELECT 1 FROM dbo.TuyenXe AS r
        WHERE r.MaBenDi = t.MaBenDen AND r.MaBenDen = t.MaBenDi
  );

INSERT dbo.TuyenXe (MaCode, TenTuyen, MaBenDi, MaBenDen, KhoangCachKm, ThoiGianPhut, TrangThai)
SELECT m.MaCode, m.TenTuyen, m.MaBenDi, m.MaBenDen, m.KhoangCachKm, m.ThoiGianPhut, 1
FROM #tuyenMoi AS m
WHERE NOT EXISTS (SELECT 1 FROM dbo.TuyenXe AS t WHERE t.MaCode = m.MaCode);
GO

/* ------------------------------------------- 2. CHUYẾN CHIỀU NGƯỢC */
DECLARE @homNay DATE = CAST(GETDATE() AS DATE);

IF OBJECT_ID('tempdb..#nguon') IS NOT NULL DROP TABLE #nguon;

SELECT rev.MaTuyen,
       c.MaXe,
       DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
               CAST(c.NgayDi AS DATETIME2(0))) AS KhoiHanh,
       c.GiaVeCoBan,
       rev.ThoiGianPhut
INTO #nguon
FROM dbo.ChuyenXe AS c
JOIN dbo.TuyenXe AS f   ON f.MaTuyen = c.MaTuyen
JOIN dbo.TuyenXe AS rev ON rev.MaBenDi = f.MaBenDen AND rev.MaBenDen = f.MaBenDi
WHERE c.NgayDi >= @homNay
  /* CHỈ nhân bản từ chiều "gốc" (bến đi có mã nhỏ hơn bến đến).
     Nếu nhân bản cả 2 chiều thì mỗi lần chạy lại sẽ sinh thêm một lớp chuyến
     lệch 90 phút -> script không còn idempotent. */
  AND f.MaBenDi < f.MaBenDen;

INSERT dbo.ChuyenXe (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai)
SELECT n.MaTuyen,
       n.MaXe,
       CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS DATE),
       CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS TIME),
       DATEADD(MINUTE, n.ThoiGianPhut, DATEADD(MINUTE, 90, n.KhoiHanh)),
       n.GiaVeCoBan,
       1
FROM #nguon AS n
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.ChuyenXe AS x
    WHERE x.MaTuyen      = n.MaTuyen
      AND x.NgayDi       = CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS DATE)
      AND x.GioKhoiHanh  = CAST(DATEADD(MINUTE, 90, n.KhoiHanh) AS TIME)
      AND x.MaXe         = n.MaXe
);
GO

DROP TABLE IF EXISTS #tuyenMoi;
DROP TABLE IF EXISTS #nguon;
GO

/* ------------------------------------------- 3. KIỂM TRA */
-- Tuyến nào vẫn chưa có chiều về?
SELECT COUNT(*) AS TuyenThieuChieuVe
FROM dbo.TuyenXe AS t
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.TuyenXe AS r
    WHERE r.MaBenDi = t.MaBenDen AND r.MaBenDen = t.MaBenDi
);

-- Số chuyến mỗi chiều của vài tuyến tiêu biểu
SELECT f.MaCode AS ChieuDi, rev.MaCode AS ChieuVe,
       (SELECT COUNT(*) FROM dbo.ChuyenXe c WHERE c.MaTuyen = f.MaTuyen)   AS SoChuyenDi,
       (SELECT COUNT(*) FROM dbo.ChuyenXe c WHERE c.MaTuyen = rev.MaTuyen) AS SoChuyenVe
FROM dbo.TuyenXe AS f
JOIN dbo.TuyenXe AS rev ON rev.MaBenDi = f.MaBenDen AND rev.MaBenDen = f.MaBenDi
WHERE f.MaBenDi < f.MaBenDen
ORDER BY f.MaCode;
GO

GO


/* ================= 07_huy_hoan_tien.sql ================= */

PRINT N'>>> 07_huy_hoan_tien.sql';
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* =============================================================================
   07_huy_hoan_tien.sql — Hủy đơn & hoàn tiền
   -----------------------------------------------------------------------------
   Thêm 3 cột vào dbo.DatCho để lưu vết khi khách hủy đơn:
     SoTienHoan  : số tiền thực hoàn (0 nếu hủy sát giờ, NULL nếu chưa hủy)
     NgayHuy     : thời điểm khách bấm hủy
     LyDoHuy     : lý do khách chọn (không bắt buộc)

   Trạng thái hoàn tiền của giao dịch dùng sẵn ThanhToan.TrangThai = 3
   (đã được định nghĩa trong 01_schema.sql: 0 khởi tạo, 1 thành công,
   2 thất bại, 3 hoàn tiền) nên KHÔNG cần bảng mới.

   Chạy lại nhiều lần không lỗi (mỗi cột kiểm tra COL_LENGTH trước khi thêm).
   ============================================================================= */
GO
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH('dbo.DatCho', 'SoTienHoan') IS NULL
    ALTER TABLE dbo.DatCho ADD SoTienHoan DECIMAL(18,0) NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'NgayHuy') IS NULL
    ALTER TABLE dbo.DatCho ADD NgayHuy DATETIME2(0) NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'LyDoHuy') IS NULL
    ALTER TABLE dbo.DatCho ADD LyDoHuy NVARCHAR(200) NULL;
GO

/* Số tiền hoàn không được âm và không vượt quá tổng tiền đơn */
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_DatCho_SoTienHoan')
    ALTER TABLE dbo.DatCho ADD CONSTRAINT CK_DatCho_SoTienHoan
        CHECK (SoTienHoan IS NULL OR (SoTienHoan >= 0 AND SoTienHoan <= TongTien));
GO

/* Tra cứu nhanh đơn đã hủy / đã hoàn tiền */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DatCho_NgayHuy')
    CREATE INDEX IX_DatCho_NgayHuy ON dbo.DatCho (NgayHuy)
        INCLUDE (MaKhachHang, SoTienHoan) WHERE NgayHuy IS NOT NULL;
GO

PRINT N'07_huy_hoan_tien.sql: xong.';
GO

GO


/* ================= 08_hoan_tien_cong_tt.sql ================= */

PRINT N'>>> 08_hoan_tien_cong_tt.sql';
GO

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

GO


/* ================= 09_bo_ghe_vip.sql ================= */

PRINT N'>>> 09_bo_ghe_vip.sql';
GO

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

GO


/* ================= 10_bao_mat_nghiep_vu.sql ================= */

PRINT N'>>> 10_bao_mat_nghiep_vu.sql';
GO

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

GO


/* ================= 11_quan_tri_danh_muc.sql ================= */

PRINT N'>>> 11_quan_tri_danh_muc.sql';
GO

/* =============================================================================
   11 — QUẢN TRỊ DANH MỤC: TUYẾN / NHÀ XE / XE / GIÁ

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 11_quan_tri_danh_muc.sql

   Nội dung:
     1. TuyenXe.GiaVeCoBan  — giá mặc định theo tuyến
     2. NhaXe.TinhThanh     — vùng hoạt động (lọc xe theo tuyến)
     3. Xe.VipMoiTang       — số ghế VIP mỗi tầng khi sinh sơ đồ
     4. CauHinh             — PhuThuVip (%), ThoiGianQuayDau (phút)
     5. Trigger sinh ghế áp phụ thu VIP
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

GO

/* ------------------------- 1. Giá mặc định theo tuyến ------------------- */
IF COL_LENGTH('dbo.TuyenXe', 'GiaVeCoBan') IS NULL
    ALTER TABLE dbo.TuyenXe ADD GiaVeCoBan DECIMAL(18,0) NULL;
GO

/* Lấy giá của chuyến gần nhất làm giá mặc định */
UPDATE t
SET    t.GiaVeCoBan = x.Gia
FROM   dbo.TuyenXe AS t
CROSS APPLY (
    SELECT TOP 1 c.GiaVeCoBan AS Gia
    FROM   dbo.ChuyenXe AS c
    WHERE  c.MaTuyen = t.MaTuyen
    ORDER BY c.NgayDi DESC, c.MaChuyen DESC
) AS x
WHERE  t.GiaVeCoBan IS NULL;
GO

/* Tuyến chưa từng có chuyến: ước tính 1.000đ/km, tối thiểu 100.000đ */
UPDATE dbo.TuyenXe
SET    GiaVeCoBan = CASE
                        WHEN KhoangCachKm IS NOT NULL AND KhoangCachKm > 0
                            THEN CAST(ROUND(KhoangCachKm * 1000, -3) AS DECIMAL(18,0))
                        ELSE 200000
                    END
WHERE  GiaVeCoBan IS NULL;
GO

/* --------------------------- 2. Vùng nhà xe ---------------------------- */
IF COL_LENGTH('dbo.NhaXe', 'TinhThanh') IS NULL
    ALTER TABLE dbo.NhaXe ADD TinhThanh NVARCHAR(100) NULL;
GO

UPDATE dbo.NhaXe
SET    TinhThanh = CASE MaCode
                        WHEN 'PN'  THEN N'TP. Hồ Chí Minh'
                        WHEN 'HV'  THEN N'TP. Hồ Chí Minh'
                        WHEN 'CN'  THEN N'Lâm Đồng'
                        WHEN 'DB'  THEN N'Cần Thơ'
                        WHEN 'TL'  THEN N'Hà Nội'
                        WHEN 'TNG' THEN N'Đắk Lắk'
                        WHEN 'DBL' THEN N'Hải Phòng'
                        WHEN 'HHL' THEN N'Hà Nội'
                        ELSE TinhThanh
                    END
WHERE  TinhThanh IS NULL;
GO

/* ------------------------- 3. Số ghế VIP mỗi tầng ---------------------- */
IF COL_LENGTH('dbo.Xe', 'VipMoiTang') IS NULL
    ALTER TABLE dbo.Xe ADD VipMoiTang TINYINT NOT NULL
        CONSTRAINT DF_Xe_VipMoiTang DEFAULT (0);
GO

/* ------------------------------ 4. Cấu hình ---------------------------- */
IF OBJECT_ID(N'dbo.CauHinh', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CauHinh
    (
        Khoa   VARCHAR(50)  NOT NULL CONSTRAINT PK_CauHinh PRIMARY KEY,
        GiaTri NVARCHAR(200) NOT NULL,
        MoTa   NVARCHAR(255) NULL
    );
END;
GO

MERGE dbo.CauHinh AS t
USING (VALUES
    ('PhuThuVip',       '0',  N'Phụ thu ghế VIP (%) so với giá cơ bản'),
    ('ThoiGianQuayDau', '30', N'Thời gian quay đầu tối thiểu (phút) giữa hai chuyến của cùng xe')
) AS s (Khoa, GiaTri, MoTa)
ON t.Khoa = s.Khoa
WHEN NOT MATCHED THEN
    INSERT (Khoa, GiaTri, MoTa) VALUES (s.Khoa, s.GiaTri, s.MoTa);
GO

/* ------------------- 5. Trigger sinh ghế áp phụ thu VIP ---------------- */
CREATE OR ALTER TRIGGER dbo.TR_ChuyenXe_SinhGhe
ON dbo.ChuyenXe
AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @phuThu DECIMAL(5,2) =
        ISNULL((SELECT TRY_CAST(GiaTri AS DECIMAL(5,2))
                FROM dbo.CauHinh WHERE Khoa = 'PhuThuVip'), 0);

    INSERT INTO dbo.ChuyenXe_Ghe (MaChuyen, MaGhe, GiaVe, TrangThai)
    SELECT  i.MaChuyen,
            g.MaGhe,
            CAST(i.GiaVeCoBan *
                 CASE WHEN g.LoaiGhe = 2 THEN 1 + @phuThu / 100.0 ELSE 1 END
                 AS DECIMAL(18,0)),
            0
    FROM inserted AS i
    JOIN dbo.Ghe AS g ON g.MaXe = i.MaXe;
END;
GO

PRINT N'=== 11: đã thêm giá tuyến, vùng nhà xe, phụ thu VIP, cấu hình ===';
GO

GO


/* ================= 12_sua_tinh_thanh.sql ================= */

PRINT N'>>> 12_sua_tinh_thanh.sql';
GO

/* =============================================================================
   12 — SỬA DỮ LIỆU TỈNH/THÀNH BỊ MÓ HIỂU UNICODE

   Bản 11 chạy qua sqlcmd không bật UTF-8 nên các literal tiếng Việt trong
   UPDATE NhaXe.TinhThanh bị lưu thành mojibake ("TP. Há»“ ChÃ­ Minh").
   Script này ghi lại bằng NCHAR() — không phụ thuộc codepage của file/sqlcmd.

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 12_sua_tinh_thanh.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

GO

/* TP. Hồ Chí Minh  (ồ = U+1ED3, í = U+00ED) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'TP. H' + NCHAR(7891) + N' Ch' + NCHAR(237) + N' Minh'
WHERE  MaCode IN ('PN', 'HV');
GO

/* Lâm Đồng  (â = U+00E2, Đ = U+0110, ồ = U+1ED3) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'L' + NCHAR(226) + N'm ' + NCHAR(272) + NCHAR(7891) + N'ng'
WHERE  MaCode = 'CN';
GO

/* Cần Thơ  (ầ = U+1EA7, ơ = U+01A1) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'C' + NCHAR(7847) + N'n Th' + NCHAR(417)
WHERE  MaCode = 'DB';
GO

/* Hà Nội  (à = U+00E0, ộ = U+1ED9) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'H' + NCHAR(224) + N' N' + NCHAR(7897) + N'i'
WHERE  MaCode IN ('TL', 'HHL');
GO

/* Đắk Lắk  (Đ = U+0110, ắ = U+1EAF) */
UPDATE dbo.NhaXe
SET    TinhThanh = NCHAR(272) + NCHAR(7855) + N'k L' + NCHAR(7855) + N'k'
WHERE  MaCode = 'TNG';
GO

/* Hải Phòng  (ả = U+1EA3, ò = U+00F2) */
UPDATE dbo.NhaXe
SET    TinhThanh = N'H' + NCHAR(7843) + N'i Ph' + NCHAR(242) + N'ng'
WHERE  MaCode = 'DBL';
GO

SELECT MaCode, TenNhaXe, TinhThanh, LEN(TinhThanh) AS DoDai
FROM   dbo.NhaXe
ORDER BY MaNhaXe;
GO

PRINT N'=== 12: đã sửa tỉnh/thành nhà xe ===';
GO

GO


/* ================= 13_xay_dung_lai_lich_chay.sql ================= */

PRINT N'>>> 13_xay_dung_lai_lich_chay.sql';
GO

/* =============================================================================
   13 — XÂY DỰNG LẠI DỮ LIỆU CHUYẾN XE & NHÀ XE THEO THỰC TẾ

   Mục tiêu:
     - Mở rộng đội xe cho từng nhà xe (đủ xe để chạy nhiều chuyến/ngày).
     - Thêm nhà xe Miền Trung (Đà Nẵng) phủ tuyến miền Trung.
     - Xóa các chuyến TƯƠNG LAI không có đơn nào (giữ chuyến đã có đơn).
     - Sinh lịch chạy 21 ngày, mỗi xe chạy tuần tự, không trùng giờ
       (thời gian bận = thời gian tuyến × 2 + 30 phút quay đầu).
     - Nhà xe phải ở một trong hai đầu tuyến (đi hoặc đến).

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 13_xay_dung_lai_lich_chay.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO

GO

/* ---------- 0. Giá chiều về Vũng Tàu cho khớp chiều đi ---------- */
UPDATE dbo.TuyenXe SET GiaVeCoBan = 160000 WHERE MaCode = 'VTU-SGN';
GO

/* ---------- 1. Nhà xe Miền Trung (Đà Nẵng) ---------- */
IF NOT EXISTS (SELECT 1 FROM dbo.NhaXe WHERE MaCode = 'MT')
BEGIN
    INSERT INTO dbo.NhaXe
        (MaCode, TenNhaXe, MoTa, MauLogo, AnhUrl, DiemDanhGia, SoDanhGia, TinhThanh, TrangThai)
    VALUES
        ('MT',
         N'Mi' + NCHAR(7873) + N'n Trung Express',
         N'Xe giuong nam tuyen mien Trung',
         '#0E7490', NULL, 4.6, 1540,
         NCHAR(272) + NCHAR(224) + N' N' + NCHAR(7861) + N'ng',
         1);
END;
GO

/* ---------- 2. Thêm xe cho các nhà xe ---------- */
DECLARE @t40 NVARCHAR(50) = N'Gi' + NCHAR(432) + NCHAR(7901) + N'ng n' + NCHAR(7857) + N'm 40 ch' + NCHAR(7895);
DECLARE @t34 NVARCHAR(50) = N'Gi' + NCHAR(432) + NCHAR(7901) + N'ng n' + NCHAR(7857) + N'm 34 ch' + NCHAR(7895);
DECLARE @t22 NVARCHAR(50) = N'Limousine 22 ch' + NCHAR(7895);
DECLARE @t45 NVARCHAR(50) = N'Gh' + NCHAR(7871) + N' ng' + NCHAR(7891) + N'i 45 ch' + NCHAR(7895);

CREATE TABLE #xe
(
    BienSo     VARCHAR(15),
    LoaiXe     NVARCHAR(50),
    SoTang     TINYINT,
    SoGhe      SMALLINT,
    VipMoiTang TINYINT,
    MaNhaXe    VARCHAR(20)
);

INSERT INTO #xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, MaNhaXe) VALUES
-- Phương Nam (TP.HCM) -> 12 xe
('51B-123.46', @t40, 2, 40, 0, 'PN'),
('51B-123.47', @t40, 2, 40, 0, 'PN'),
('51B-123.48', @t40, 2, 40, 0, 'PN'),
('51B-123.49', @t34, 2, 34, 0, 'PN'),
('51B-123.50', @t34, 2, 34, 0, 'PN'),
('51B-123.51', @t22, 1, 22, 0, 'PN'),
('51B-123.52', @t22, 1, 22, 0, 'PN'),
('51B-123.53', @t40, 2, 40, 0, 'PN'),
('51B-123.54', @t40, 2, 40, 0, 'PN'),
('51B-123.55', @t45, 1, 45, 0, 'PN'),
('51B-123.56', @t45, 1, 45, 0, 'PN'),
-- Hải Vân (TP.HCM) -> 10 xe
('51B-678.91', @t22, 1, 22, 0, 'HV'),
('51B-678.92', @t22, 1, 22, 0, 'HV'),
('51B-678.93', @t22, 1, 22, 0, 'HV'),
('51B-678.94', @t40, 2, 40, 0, 'HV'),
('51B-678.95', @t40, 2, 40, 0, 'HV'),
('51B-678.96', @t34, 2, 34, 0, 'HV'),
('51B-678.97', @t34, 2, 34, 0, 'HV'),
('51B-678.98', @t45, 1, 45, 0, 'HV'),
('51B-678.99', @t45, 1, 45, 0, 'HV'),
-- Cao Nguyên (Lâm Đồng) -> 6 xe
('49B-111.23', @t40, 2, 40, 0, 'CN'),
('49B-111.24', @t40, 2, 40, 0, 'CN'),
('49B-111.25', @t34, 2, 34, 0, 'CN'),
('49B-111.26', @t34, 2, 34, 0, 'CN'),
('49B-111.27', @t22, 1, 22, 0, 'CN'),
-- Đồng Bằng (Cần Thơ) -> 4 xe
('65B-333.45', @t34, 2, 34, 0, 'DB'),
('65B-333.46', @t40, 2, 40, 0, 'DB'),
('65B-333.47', @t22, 1, 22, 0, 'DB'),
-- Thăng Long (Hà Nội) -> 8 xe
('29B-100.04', @t40, 2, 40, 0, 'TL'),
('29B-100.05', @t40, 2, 40, 0, 'TL'),
('29B-100.06', @t34, 2, 34, 0, 'TL'),
('29B-100.07', @t34, 2, 34, 0, 'TL'),
('29B-100.08', @t22, 1, 22, 0, 'TL'),
-- Tây Nguyên (Đắk Lắk) -> 4 xe
('47B-200.04', @t40, 2, 40, 0, 'TNG'),
-- Đông Bắc (Hải Phòng) -> 4 xe
('15B-300.04', @t45, 1, 45, 0, 'DBL'),
-- Hồng Hà (Hà Nội) -> 6 xe
('29B-400.03', @t40, 2, 40, 0, 'HHL'),
('29B-400.04', @t40, 2, 40, 0, 'HHL'),
('29B-400.05', @t34, 2, 34, 0, 'HHL'),
('29B-400.06', @t22, 1, 22, 0, 'HHL'),
-- Miền Trung (Đà Nẵng) -> 5 xe
('43B-500.01', @t40, 2, 40, 0, 'MT'),
('43B-500.02', @t40, 2, 40, 0, 'MT'),
('43B-500.03', @t34, 2, 34, 0, 'MT'),
('43B-500.04', @t34, 2, 34, 0, 'MT'),
('43B-500.05', @t22, 1, 22, 0, 'MT');

INSERT INTO dbo.Xe (BienSo, LoaiXe, SoTang, SoGhe, VipMoiTang, TrangThai, MaNhaXe)
SELECT x.BienSo, x.LoaiXe, x.SoTang, x.SoGhe, x.VipMoiTang, 1, n.MaNhaXe
FROM #xe AS x
JOIN dbo.NhaXe AS n ON n.MaCode = x.MaNhaXe
WHERE NOT EXISTS (SELECT 1 FROM dbo.Xe AS e WHERE e.BienSo = x.BienSo);

/* ---------- 3. Sinh sơ đồ ghế cho xe mới ---------- */
;WITH so AS (
    SELECT TOP (80) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects
),
g AS (
    SELECT x.MaXe, x.SoGhe, x.SoTang, x.VipMoiTang, t.tang, s.n,
           CEILING(x.SoGhe * 1.0 / x.SoTang) AS MoiTang
    FROM dbo.Xe AS x
    JOIN (SELECT 1 AS tang UNION ALL SELECT 2) AS t ON t.tang <= x.SoTang
    JOIN so AS s ON s.n <= CEILING(x.SoGhe * 1.0 / x.SoTang)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Ghe AS g2 WHERE g2.MaXe = x.MaXe)
)
INSERT INTO dbo.Ghe (MaXe, SoGhe, Tang, ViTri, LoaiGhe)
SELECT MaXe,
       CONCAT(CHAR(64 + tang), RIGHT('0' + CAST(n AS VARCHAR(3)), 2)),
       tang, n,
       CASE WHEN n <= VipMoiTang THEN 2 ELSE 1 END
FROM g
WHERE (tang - 1) * MoiTang + n <= SoGhe;

DROP TABLE #xe;
GO

/* ---------- 4. Xóa chuyến tương lai KHÔNG có đơn nào ---------- */
DELETE g
FROM dbo.ChuyenXe_Ghe AS g
JOIN dbo.ChuyenXe AS c ON c.MaChuyen = g.MaChuyen
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND NOT EXISTS (SELECT 1 FROM dbo.DatCho AS d WHERE d.MaChuyen = c.MaChuyen);

DELETE c
FROM dbo.ChuyenXe AS c
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND NOT EXISTS (SELECT 1 FROM dbo.DatCho AS d WHERE d.MaChuyen = c.MaChuyen);
GO

/* ---------- 4b. Index tăng tốc kiểm tra xe bận ---------- */
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_ChuyenXe_Xe_Ngay'
                 AND object_id = OBJECT_ID('dbo.ChuyenXe'))
    CREATE INDEX IX_ChuyenXe_Xe_Ngay
        ON dbo.ChuyenXe (MaXe, NgayDi)
        INCLUDE (GioKhoiHanh, MaTuyen, TrangThai);
GO

/* ---------- 5. Mẫu giờ chạy theo độ dài tuyến ---------- */
CREATE TABLE #mau (MaTuyen INT, Gio TIME(0), ThuTu INT);

INSERT INTO #mau (MaTuyen, Gio, ThuTu)
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('06:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('11:00' AS TIME(0)), 2
    UNION ALL SELECT CAST('16:00' AS TIME(0)), 3
) AS v
WHERE t.ThoiGianPhut <= 240
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('06:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('11:00' AS TIME(0)), 2
    UNION ALL SELECT CAST('20:00' AS TIME(0)), 3
) AS v
WHERE t.ThoiGianPhut BETWEEN 241 AND 540
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (
    SELECT CAST('07:00' AS TIME(0)) AS Gio, 1 AS ThuTu
    UNION ALL SELECT CAST('20:00' AS TIME(0)), 2
) AS v
WHERE t.ThoiGianPhut BETWEEN 541 AND 1080
UNION ALL
SELECT t.MaTuyen, v.Gio, v.ThuTu
FROM dbo.TuyenXe AS t
CROSS APPLY (SELECT CAST('08:00' AS TIME(0)) AS Gio, 1 AS ThuTu) AS v
WHERE t.ThoiGianPhut > 1080;
GO

/* ---------- 6. Sinh lịch 21 ngày, không trùng giờ ---------- */
DECLARE @start DATE = CAST(GETDATE() AS DATE);
DECLARE @end   DATE = DATEADD(DAY, 21, @start);
DECLARE @ngay  DATE = @start;

DECLARE @maTuyen INT, @gio TIME(0), @phut INT, @gia DECIMAL(18,0);
DECLARE @startDt DATETIME2(0), @busyUntil DATETIME2(0), @maXe INT;

DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT MaTuyen, Gio FROM #mau ORDER BY ThuTu, Gio, MaTuyen;

WHILE @ngay <= @end
BEGIN
    OPEN cur;
    FETCH NEXT FROM cur INTO @maTuyen, @gio;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        SELECT @phut = ThoiGianPhut, @gia = GiaVeCoBan
        FROM dbo.TuyenXe WHERE MaTuyen = @maTuyen;

        SET @startDt = DATEADD(MINUTE,
            DATEDIFF(MINUTE, CAST('00:00' AS TIME), @gio),
            CAST(@ngay AS DATETIME2(0)));

        SET @busyUntil = DATEADD(MINUTE, (@phut * 2) + 30, @startDt);
        SET @maXe = NULL;

        SELECT TOP 1 @maXe = x.MaXe
        FROM dbo.Xe AS x
        JOIN dbo.NhaXe AS n ON n.MaNhaXe = x.MaNhaXe
        JOIN dbo.TuyenXe AS t ON t.MaTuyen = @maTuyen
        JOIN dbo.BenXe AS bd ON bd.MaBen = t.MaBenDi
        JOIN dbo.BenXe AS bn ON bn.MaBen = t.MaBenDen
        WHERE x.TrangThai = 1
          AND n.TrangThai = 1
          AND (n.TinhThanh = bd.TinhThanh OR n.TinhThanh = bn.TinhThanh)
          AND NOT EXISTS (
              SELECT 1
              FROM dbo.ChuyenXe AS c
              JOIN dbo.TuyenXe AS ct ON ct.MaTuyen = c.MaTuyen
              WHERE c.MaXe = x.MaXe
                AND c.TrangThai <> 0
                AND @startDt < DATEADD(MINUTE, (ct.ThoiGianPhut * 2) + 30,
                        DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                                CAST(c.NgayDi AS DATETIME2(0))))
                AND DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                            CAST(c.NgayDi AS DATETIME2(0))) < @busyUntil
          )
        ORDER BY x.SoGhe DESC, x.MaXe;

        IF @maXe IS NOT NULL
        BEGIN
            INSERT INTO dbo.ChuyenXe
                (MaTuyen, MaXe, NgayDi, GioKhoiHanh, GioDenDuKien, GiaVeCoBan, TrangThai, NgayTao)
            VALUES
                (@maTuyen, @maXe, @ngay, @gio,
                 DATEADD(MINUTE, @phut, @startDt), @gia, 1, SYSDATETIME());
        END

        FETCH NEXT FROM cur INTO @maTuyen, @gio;
    END

    CLOSE cur;
    SET @ngay = DATEADD(DAY, 1, @ngay);
END

DEALLOCATE cur;
DROP TABLE #mau;
GO

/* ---------- 7. Kiểm tra ---------- */
SELECT COUNT(*) AS SoNhaXe FROM dbo.NhaXe;
SELECT COUNT(*) AS SoXe FROM dbo.Xe;
SELECT COUNT(*) AS SoChuyenTuongLai FROM dbo.ChuyenXe
WHERE NgayDi >= CAST(GETDATE() AS DATE);

;WITH t AS (
    SELECT c.MaChuyen, c.MaXe,
           DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                   CAST(c.NgayDi AS DATETIME2(0))) AS StartDt,
           DATEADD(MINUTE, (ty.ThoiGianPhut * 2) + 30,
                   DATEADD(MINUTE, DATEDIFF(MINUTE, CAST('00:00' AS TIME), c.GioKhoiHanh),
                           CAST(c.NgayDi AS DATETIME2(0)))) AS EndDt
    FROM dbo.ChuyenXe AS c
    JOIN dbo.TuyenXe AS ty ON ty.MaTuyen = c.MaTuyen
    WHERE c.TrangThai <> 0 AND c.NgayDi >= CAST(GETDATE() AS DATE)
),
o AS (
    SELECT *, LAG(EndDt) OVER (PARTITION BY MaXe ORDER BY StartDt) AS PrevEnd
    FROM t
)
SELECT COUNT(*) AS SoChuyenTrungGio FROM o WHERE PrevEnd IS NOT NULL AND StartDt < PrevEnd;

SELECT COUNT(*) AS SoChuyenKhacVung
FROM dbo.ChuyenXe AS c
JOIN dbo.Xe AS x ON x.MaXe = c.MaXe
LEFT JOIN dbo.NhaXe AS n ON n.MaNhaXe = x.MaNhaXe
JOIN dbo.TuyenXe AS t ON t.MaTuyen = c.MaTuyen
JOIN dbo.BenXe AS bd ON bd.MaBen = t.MaBenDi
JOIN dbo.BenXe AS bn ON bn.MaBen = t.MaBenDen
WHERE c.NgayDi >= CAST(GETDATE() AS DATE)
  AND c.TrangThai <> 0
  AND n.TinhThanh IS NOT NULL
  AND n.TinhThanh <> bd.TinhThanh
  AND n.TinhThanh <> bn.TinhThanh;
GO

GO


/* ================= 14_diem_thuong_ma_giam_gia.sql ================= */

PRINT N'>>> 14_diem_thuong_ma_giam_gia.sql';
GO

/* =============================================================================
   14 — ĐIỂM THƯỞNG & MÃ GIẢM GIÁ

   - MaGiamGia : mã công khai / mã đổi điểm / mã cá nhân
   - DiemThuong: sổ điểm (+10 mỗi chuyến, -điểm khi đổi mã)
   - DatCho    : thêm MaGiamGia + SoTienGiam

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 14_diem_thuong_ma_giam_gia.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

GO

/* ------------------------------ MÃ GIẢM GIÁ ---------------------------- */
IF OBJECT_ID(N'dbo.MaGiamGia', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaGiamGia
    (
        MaGiamGia    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaGiamGia PRIMARY KEY,
        MaCode       VARCHAR(30)       NOT NULL,
        Ten          NVARCHAR(150)     NOT NULL,
        MoTa         NVARCHAR(255)     NULL,
        Loai         TINYINT           NOT NULL,          -- 1: %, 2: số tiền
        GiaTri       DECIMAL(18,0)     NOT NULL,
        GiaTriToiDa  DECIMAL(18,0)     NULL,              -- trần giảm cho loại %
        DonToiThieu  DECIMAL(18,0)     NOT NULL CONSTRAINT DF_MaGiamGia_DonToiThieu DEFAULT (0),
        NgayBatDau   DATETIME2(0)      NULL,
        NgayKetThuc  DATETIME2(0)      NULL,
        SoLuong      INT               NULL,              -- NULL = không giới hạn
        DaDung       INT               NOT NULL CONSTRAINT DF_MaGiamGia_DaDung DEFAULT (0),
        MoiKhach     INT               NOT NULL CONSTRAINT DF_MaGiamGia_MoiKhach DEFAULT (1),
        DiemDoi      INT               NOT NULL CONSTRAINT DF_MaGiamGia_DiemDoi DEFAULT (0),
        MaKhachHang  INT               NULL,              -- NULL = công khai
        TrangThai    TINYINT           NOT NULL CONSTRAINT DF_MaGiamGia_TrangThai DEFAULT (1),
        NgayTao      DATETIME2(0)      NOT NULL CONSTRAINT DF_MaGiamGia_NgayTao DEFAULT (SYSDATETIME()),

        CONSTRAINT UQ_MaGiamGia_MaCode UNIQUE (MaCode),
        CONSTRAINT FK_MaGiamGia_KhachHang FOREIGN KEY (MaKhachHang)
            REFERENCES dbo.KhachHang (MaKhachHang),
        CONSTRAINT CK_MaGiamGia_Loai CHECK (Loai IN (1, 2)),
        CONSTRAINT CK_MaGiamGia_GiaTri CHECK (GiaTri > 0)
    );
END;
GO

/* ------------------------- ĐƠN HÀNG: GIẢM GIÁ -------------------------- */
IF COL_LENGTH('dbo.DatCho', 'MaGiamGia') IS NULL
    ALTER TABLE dbo.DatCho ADD MaGiamGia INT NULL;
GO

IF COL_LENGTH('dbo.DatCho', 'SoTienGiam') IS NULL
    ALTER TABLE dbo.DatCho ADD SoTienGiam DECIMAL(18,0) NOT NULL
        CONSTRAINT DF_DatCho_SoTienGiam DEFAULT (0);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DatCho_MaGiamGia')
    ALTER TABLE dbo.DatCho ADD CONSTRAINT FK_DatCho_MaGiamGia
        FOREIGN KEY (MaGiamGia) REFERENCES dbo.MaGiamGia (MaGiamGia);
GO

/* ------------------------------ SỔ ĐIỂM -------------------------------- */
IF OBJECT_ID(N'dbo.DiemThuong', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiemThuong
    (
        MaDiem      BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DiemThuong PRIMARY KEY,
        MaKhachHang INT           NOT NULL,
        MaDatCho    INT           NULL,
        MaGiamGia   INT           NULL,
        SoDiem      INT           NOT NULL,             -- + cộng, - trừ
        Loai        TINYINT       NOT NULL,             -- 1: cộng chuyến, 2: đổi mã, 3: điều chỉnh
        MoTa        NVARCHAR(255) NULL,
        NgayTao     DATETIME2(0)  NOT NULL CONSTRAINT DF_DiemThuong_NgayTao DEFAULT (SYSDATETIME()),

        CONSTRAINT FK_DiemThuong_KhachHang FOREIGN KEY (MaKhachHang)
            REFERENCES dbo.KhachHang (MaKhachHang),
        CONSTRAINT FK_DiemThuong_DatCho FOREIGN KEY (MaDatCho)
            REFERENCES dbo.DatCho (MaDatCho),
        CONSTRAINT FK_DiemThuong_MaGiamGia FOREIGN KEY (MaGiamGia)
            REFERENCES dbo.MaGiamGia (MaGiamGia),
        CONSTRAINT CK_DiemThuong_Loai CHECK (Loai IN (1, 2, 3))
    );

    /* Mỗi đơn chỉ được cộng điểm một lần */
    CREATE UNIQUE INDEX UX_DiemThuong_CongChuyen
        ON dbo.DiemThuong (MaDatCho)
        WHERE Loai = 1 AND MaDatCho IS NOT NULL;
END;
GO

/* --------------------------- MÃ MẪU ------------------------------- */
MERGE dbo.MaGiamGia AS t
USING (VALUES
    ('WELCOME20', N'Giảm 20.000đ cho khách mới', N'Đơn từ 100.000đ', 2, 20000, NULL, 100000, NULL, NULL, NULL, 1, 0, 1),
    ('SGN50',     N'Giảm 50.000đ tuyến Sài Gòn',  N'Đơn từ 300.000đ', 2, 50000, NULL, 300000, NULL, NULL, NULL, 1, 0, 1),
    ('VIP10',     N'Giảm 10% tối đa 50.000đ',     N'Đơn từ 200.000đ', 1, 10,    50000, 200000, NULL, NULL, NULL, 1, 0, 1),
    ('CUOITUAN15',N'Cuối tuần giảm 15%',           N'Đơn từ 250.000đ', 1, 15,    60000, 250000, NULL, NULL, NULL, 1, 0, 1),
    ('DIEM100',   N'Đổi 100 điểm — giảm 30.000đ', N'Đơn từ 150.000đ', 2, 30000, NULL, 150000, NULL, NULL, NULL, 1, 100, 1),
    ('DIEM200',   N'Đổi 200 điểm — giảm 70.000đ', N'Đơn từ 300.000đ', 2, 70000, NULL, 300000, NULL, NULL, NULL, 1, 200, 1)
) AS s (MaCode, Ten, MoTa, Loai, GiaTri, GiaTriToiDa, DonToiThieu,
        NgayBatDau, NgayKetThuc, SoLuong, MoiKhach, DiemDoi, TrangThai)
ON t.MaCode = s.MaCode
WHEN NOT MATCHED THEN
    INSERT (MaCode, Ten, MoTa, Loai, GiaTri, GiaTriToiDa, DonToiThieu,
            NgayBatDau, NgayKetThuc, SoLuong, MoiKhach, DiemDoi, TrangThai)
    VALUES (s.MaCode, s.Ten, s.MoTa, s.Loai, s.GiaTri, s.GiaTriToiDa, s.DonToiThieu,
            s.NgayBatDau, s.NgayKetThuc, s.SoLuong, s.MoiKhach, s.DiemDoi, s.TrangThai);
GO

SELECT MaCode, Ten, Loai, GiaTri, DiemDoi, MaKhachHang, TrangThai
FROM dbo.MaGiamGia ORDER BY MaGiamGia;
GO

PRINT N'=== 14: đã thêm điểm thưởng & mã giảm giá ===';
GO

GO


/* ================= 15_sua_ten_ma_giam_gia.sql ================= */

PRINT N'>>> 15_sua_ten_ma_giam_gia.sql';
GO

SET NOCOUNT ON;
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(71) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(50) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(111) + NCHAR(32) + NCHAR(107) + NCHAR(104) + NCHAR(225) + NCHAR(99) + NCHAR(104) + NCHAR(32) + NCHAR(109) + NCHAR(7899) + NCHAR(105), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(49) + NCHAR(48) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'WELCOME20';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(71) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(53) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) + NCHAR(32) + NCHAR(116) + NCHAR(117) + NCHAR(121) + NCHAR(7871) + NCHAR(110) + NCHAR(32) + NCHAR(83) + NCHAR(224) + NCHAR(105) + NCHAR(32) + NCHAR(71) + NCHAR(242) + NCHAR(110), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(51) + NCHAR(48) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'SGN50';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(71) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(49) + NCHAR(48) + NCHAR(37) + NCHAR(32) + NCHAR(116) + NCHAR(7889) + NCHAR(105) + NCHAR(32) + NCHAR(273) + NCHAR(97) + NCHAR(32) + NCHAR(53) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(50) + NCHAR(48) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'VIP10';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(67) + NCHAR(117) + NCHAR(7889) + NCHAR(105) + NCHAR(32) + NCHAR(116) + NCHAR(117) + NCHAR(7847) + NCHAR(110) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(49) + NCHAR(53) + NCHAR(37), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(50) + NCHAR(53) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'CUOITUAN15';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(272) + NCHAR(7893) + NCHAR(105) + NCHAR(32) + NCHAR(49) + NCHAR(48) + NCHAR(48) + NCHAR(32) + NCHAR(273) + NCHAR(105) + NCHAR(7875) + NCHAR(109) + NCHAR(32) + NCHAR(8212) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(51) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(49) + NCHAR(53) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'DIEM100';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(272) + NCHAR(7893) + NCHAR(105) + NCHAR(32) + NCHAR(50) + NCHAR(48) + NCHAR(48) + NCHAR(32) + NCHAR(273) + NCHAR(105) + NCHAR(7875) + NCHAR(109) + NCHAR(32) + NCHAR(8212) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(55) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273), MoTa = NCHAR(272) + NCHAR(417) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(7915) + NCHAR(32) + NCHAR(51) + NCHAR(48) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273) WHERE MaCode = 'DIEM200';
GO
SELECT MaCode, Ten, MoTa FROM dbo.MaGiamGia ORDER BY MaGiamGia;
GO

GO


/* ================= 16_sua_ten_qua.sql ================= */

PRINT N'>>> 16_sua_ten_qua.sql';
GO

SET NOCOUNT ON;
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(77) + NCHAR(227) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(51) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273), MoTa = NCHAR(272) + NCHAR(7893) + NCHAR(105) + NCHAR(32) + NCHAR(49) + NCHAR(48) + NCHAR(48) + NCHAR(32) + NCHAR(273) + NCHAR(105) + NCHAR(7875) + NCHAR(109) WHERE MaCode = 'DIEM100';
GO
UPDATE dbo.MaGiamGia SET Ten = NCHAR(77) + NCHAR(227) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7843) + NCHAR(109) + NCHAR(32) + NCHAR(55) + NCHAR(48) + NCHAR(46) + NCHAR(48) + NCHAR(48) + NCHAR(48) + NCHAR(273), MoTa = NCHAR(272) + NCHAR(7893) + NCHAR(105) + NCHAR(32) + NCHAR(50) + NCHAR(48) + NCHAR(48) + NCHAR(32) + NCHAR(273) + NCHAR(105) + NCHAR(7875) + NCHAR(109) WHERE MaCode = 'DIEM200';
GO

GO


/* ================= 17_danh_gia.sql ================= */

PRINT N'>>> 17_danh_gia.sql';
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET NOCOUNT ON;
GO
GO

IF OBJECT_ID(N'dbo.DanhGia', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DanhGia
    (
        MaDanhGia   BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DanhGia PRIMARY KEY,
        MaKhachHang INT           NOT NULL,
        MaNhaXe     INT           NOT NULL,
        MaDatCho    INT           NULL,
        SoSao       TINYINT       NOT NULL,
        BinhLuan    NVARCHAR(1000) NULL,
        TrangThai   TINYINT       NOT NULL CONSTRAINT DF_DanhGia_TrangThai DEFAULT (1),
        NgayTao     DATETIME2(0)  NOT NULL CONSTRAINT DF_DanhGia_NgayTao DEFAULT (SYSDATETIME()),

        CONSTRAINT FK_DanhGia_KhachHang FOREIGN KEY (MaKhachHang) REFERENCES dbo.KhachHang (MaKhachHang),
        CONSTRAINT FK_DanhGia_NhaXe     FOREIGN KEY (MaNhaXe)     REFERENCES dbo.NhaXe (MaNhaXe),
        CONSTRAINT FK_DanhGia_DatCho    FOREIGN KEY (MaDatCho)    REFERENCES dbo.DatCho (MaDatCho),
        CONSTRAINT CK_DanhGia_SoSao CHECK (SoSao BETWEEN 1 AND 5),
        CONSTRAINT CK_DanhGia_TrangThai CHECK (TrangThai IN (0,1))
    );

    CREATE UNIQUE INDEX UX_DanhGia_DatCho ON dbo.DanhGia (MaDatCho) WHERE MaDatCho IS NOT NULL;
    CREATE INDEX IX_DanhGia_NhaXe ON dbo.DanhGia (MaNhaXe, NgayTao DESC);
END;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.DanhGia)
BEGIN
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (3, 1, NULL, 5, NCHAR(88) + NCHAR(101) + NCHAR(32) + NCHAR(115) + NCHAR(7841) + NCHAR(99) + NCHAR(104) + NCHAR(32) + NCHAR(115) + NCHAR(7869) + NCHAR(44) + NCHAR(32) + NCHAR(116) + NCHAR(224) + NCHAR(105) + NCHAR(32) + NCHAR(120) + NCHAR(7871) + NCHAR(32) + NCHAR(116) + NCHAR(104) + NCHAR(226) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(104) + NCHAR(105) + NCHAR(7879) + NCHAR(110) + NCHAR(44) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(7841) + NCHAR(121) + NCHAR(32) + NCHAR(273) + NCHAR(250) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7901) + NCHAR(46) + NCHAR(32) + NCHAR(83) + NCHAR(7869) + NCHAR(32) + NCHAR(116) + NCHAR(105) + NCHAR(7871) + NCHAR(112) + NCHAR(32) + NCHAR(116) + NCHAR(7909) + NCHAR(99) + NCHAR(32) + NCHAR(7911) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(104) + NCHAR(7897) + NCHAR(32) + NCHAR(110) + NCHAR(104) + NCHAR(224) + NCHAR(32) + NCHAR(120) + NCHAR(101) + NCHAR(46), 1, DATEADD(DAY, -1, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (4, 2, NULL, 4, NCHAR(71) + NCHAR(105) + NCHAR(432) + NCHAR(7901) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(110) + NCHAR(7857) + NCHAR(109) + NCHAR(32) + NCHAR(116) + NCHAR(104) + NCHAR(111) + NCHAR(7843) + NCHAR(105) + NCHAR(32) + NCHAR(109) + NCHAR(225) + NCHAR(105) + NCHAR(44) + NCHAR(32) + NCHAR(99) + NCHAR(243) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(259) + NCHAR(110) + NCHAR(32) + NCHAR(118) + NCHAR(224) + NCHAR(32) + NCHAR(110) + NCHAR(432) + NCHAR(7899) + NCHAR(99) + NCHAR(32) + NCHAR(117) + NCHAR(7889) + NCHAR(110) + NCHAR(103) + NCHAR(46) + NCHAR(32) + NCHAR(272) + NCHAR(105) + NCHAR(32) + NCHAR(273) + NCHAR(234) + NCHAR(109) + NCHAR(32) + NCHAR(104) + NCHAR(417) + NCHAR(105) + NCHAR(32) + NCHAR(7891) + NCHAR(110) + NCHAR(32) + NCHAR(109) + NCHAR(7897) + NCHAR(116) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(250) + NCHAR(116) + NCHAR(46), 1, DATEADD(DAY, -2, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (5, 5, NULL, 5, NCHAR(78) + NCHAR(104) + NCHAR(224) + NCHAR(32) + NCHAR(120) + NCHAR(101) + NCHAR(32) + NCHAR(273) + NCHAR(250) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(103) + NCHAR(105) + NCHAR(7901) + NCHAR(44) + NCHAR(32) + NCHAR(110) + NCHAR(104) + NCHAR(226) + NCHAR(110) + NCHAR(32) + NCHAR(118) + NCHAR(105) + NCHAR(234) + NCHAR(110) + NCHAR(32) + NCHAR(104) + NCHAR(7895) + NCHAR(32) + NCHAR(116) + NCHAR(114) + NCHAR(7907) + NCHAR(32) + NCHAR(110) + NCHAR(104) + NCHAR(105) + NCHAR(7879) + NCHAR(116) + NCHAR(32) + NCHAR(116) + NCHAR(236) + NCHAR(110) + NCHAR(104) + NCHAR(46) + NCHAR(32) + NCHAR(272) + NCHAR(225) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(116) + NCHAR(105) + NCHAR(7873) + NCHAR(110) + NCHAR(46), 1, DATEADD(DAY, -3, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (6, 3, NULL, 3, NCHAR(67) + NCHAR(104) + NCHAR(117) + NCHAR(121) + NCHAR(7871) + NCHAR(110) + NCHAR(32) + NCHAR(273) + NCHAR(105) + NCHAR(32) + NCHAR(7893) + NCHAR(110) + NCHAR(44) + NCHAR(32) + NCHAR(103) + NCHAR(104) + NCHAR(7871) + NCHAR(32) + NCHAR(104) + NCHAR(417) + NCHAR(105) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(7853) + NCHAR(116) + NCHAR(32) + NCHAR(118) + NCHAR(7899) + NCHAR(105) + NCHAR(32) + NCHAR(110) + NCHAR(103) + NCHAR(432) + NCHAR(7901) + NCHAR(105) + NCHAR(32) + NCHAR(99) + NCHAR(97) + NCHAR(111) + NCHAR(32) + NCHAR(116) + NCHAR(114) + NCHAR(234) + NCHAR(110) + NCHAR(32) + NCHAR(49) + NCHAR(109) + NCHAR(56) + NCHAR(46), 1, DATEADD(DAY, -4, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (1, 7, NULL, 5, NCHAR(272) + NCHAR(7863) + NCHAR(116) + NCHAR(32) + NCHAR(118) + NCHAR(233) + NCHAR(32) + NCHAR(110) + NCHAR(104) + NCHAR(97) + NCHAR(110) + NCHAR(104) + NCHAR(44) + NCHAR(32) + NCHAR(108) + NCHAR(234) + NCHAR(110) + NCHAR(32) + NCHAR(120) + NCHAR(101) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(7881) + NCHAR(32) + NCHAR(99) + NCHAR(7847) + NCHAR(110) + NCHAR(32) + NCHAR(113) + NCHAR(117) + NCHAR(233) + NCHAR(116) + NCHAR(32) + NCHAR(109) + NCHAR(227) + NCHAR(32) + NCHAR(81) + NCHAR(82) + NCHAR(46) + NCHAR(32) + NCHAR(82) + NCHAR(7845) + NCHAR(116) + NCHAR(32) + NCHAR(116) + NCHAR(105) + NCHAR(7879) + NCHAR(110) + NCHAR(46), 1, DATEADD(DAY, -5, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (2, 8, NULL, 5, NCHAR(88) + NCHAR(101) + NCHAR(32) + NCHAR(109) + NCHAR(7899) + NCHAR(105) + NCHAR(44) + NCHAR(32) + NCHAR(115) + NCHAR(7841) + NCHAR(99) + NCHAR(104) + NCHAR(44) + NCHAR(32) + NCHAR(116) + NCHAR(224) + NCHAR(105) + NCHAR(32) + NCHAR(120) + NCHAR(7871) + NCHAR(32) + NCHAR(99) + NCHAR(104) + NCHAR(7841) + NCHAR(121) + NCHAR(32) + NCHAR(97) + NCHAR(110) + NCHAR(32) + NCHAR(116) + NCHAR(111) + NCHAR(224) + NCHAR(110) + NCHAR(46) + NCHAR(32) + NCHAR(71) + NCHAR(105) + NCHAR(97) + NCHAR(32) + NCHAR(273) + NCHAR(236) + NCHAR(110) + NCHAR(104) + NCHAR(32) + NCHAR(109) + NCHAR(236) + NCHAR(110) + NCHAR(104) + NCHAR(32) + NCHAR(114) + NCHAR(7845) + NCHAR(116) + NCHAR(32) + NCHAR(104) + NCHAR(224) + NCHAR(105) + NCHAR(32) + NCHAR(108) + NCHAR(242) + NCHAR(110) + NCHAR(103) + NCHAR(46), 1, DATEADD(DAY, -6, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (3, 6, NULL, 4, NCHAR(80) + NCHAR(104) + NCHAR(7909) + NCHAR(99) + NCHAR(32) + NCHAR(118) + NCHAR(7909) + NCHAR(32) + NCHAR(116) + NCHAR(7889) + NCHAR(116) + NCHAR(44) + NCHAR(32) + NCHAR(110) + NCHAR(104) + NCHAR(432) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(107) + NCHAR(104) + NCHAR(7903) + NCHAR(105) + NCHAR(32) + NCHAR(104) + NCHAR(224) + NCHAR(110) + NCHAR(104) + NCHAR(32) + NCHAR(116) + NCHAR(114) + NCHAR(7877) + NCHAR(32) + NCHAR(49) + NCHAR(53) + NCHAR(32) + NCHAR(112) + NCHAR(104) + NCHAR(250) + NCHAR(116) + NCHAR(46), 1, DATEADD(DAY, -7, GETDATE()));
    INSERT INTO dbo.DanhGia (MaKhachHang, MaNhaXe, MaDatCho, SoSao, BinhLuan, TrangThai, NgayTao)
    VALUES (4, 9, NULL, 5, NCHAR(78) + NCHAR(104) + NCHAR(226) + NCHAR(110) + NCHAR(32) + NCHAR(118) + NCHAR(105) + NCHAR(234) + NCHAR(110) + NCHAR(32) + NCHAR(100) + NCHAR(7877) + NCHAR(32) + NCHAR(116) + NCHAR(104) + NCHAR(432) + NCHAR(417) + NCHAR(110) + NCHAR(103) + NCHAR(44) + NCHAR(32) + NCHAR(120) + NCHAR(101) + NCHAR(32) + NCHAR(273) + NCHAR(250) + NCHAR(110) + NCHAR(103) + NCHAR(32) + NCHAR(109) + NCHAR(244) + NCHAR(32) + NCHAR(116) + NCHAR(7843) + NCHAR(46) + NCHAR(32) + NCHAR(83) + NCHAR(7869) + NCHAR(32) + NCHAR(273) + NCHAR(7863) + NCHAR(116) + NCHAR(32) + NCHAR(108) + NCHAR(7841) + NCHAR(105) + NCHAR(46), 1, DATEADD(DAY, -8, GETDATE()));
END;
GO

SELECT COUNT(*) AS SoDanhGia FROM dbo.DanhGia;
GO

GO


/* ================= 18_avatar.sql ================= */

PRINT N'>>> 18_avatar.sql';
GO

/* =============================================================================
   18 — ẢNH ĐẠI DIỆN KHÁCH HÀNG
   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 18_avatar.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

GO

IF COL_LENGTH('dbo.KhachHang', 'AnhDaiDien') IS NULL
    ALTER TABLE dbo.KhachHang ADD AnhDaiDien VARCHAR(255) NULL;
GO

PRINT N'=== 18: đã thêm cột ảnh đại diện ===';
GO

GO


/* ================= 19_bao_mat_2.sql ================= */

PRINT N'>>> 19_bao_mat_2.sql';
GO

/* =============================================================================
   19 — BỔ SUNG BẢO MẬT: KHÓA ĐĂNG NHẬP THEO TÀI KHOẢN

   - KhachHang.SoLanSai : số lần sai liên tiếp
   - KhachHang.KhoaDen  : khóa tạm đến thời điểm này

   Chạy:
     sqlcmd -S .\SQLEXPRESS -E -d BusBooking -I -i 19_bao_mat_2.sql
   ============================================================================= */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

GO

IF COL_LENGTH('dbo.KhachHang', 'SoLanSai') IS NULL
    ALTER TABLE dbo.KhachHang ADD SoLanSai INT NOT NULL
        CONSTRAINT DF_KhachHang_SoLanSai DEFAULT (0);
GO

IF COL_LENGTH('dbo.KhachHang', 'KhoaDen') IS NULL
    ALTER TABLE dbo.KhachHang ADD KhoaDen DATETIME2(0) NULL;
GO

PRINT N'=== 19: đã thêm khóa đăng nhập theo tài khoản ===';
GO

GO


/* ================= 20_bao_mat_3.sql ================= */

PRINT N'>>> 20_bao_mat_3.sql';
GO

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

GO


/* ================= 21_audit_log.sql ================= */

PRINT N'>>> 21_audit_log.sql';
GO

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

GO


/* ================= 22_thanh_toan_tai_xe.sql ================= */

PRINT N'>>> 22_thanh_toan_tai_xe.sql';
GO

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

GO


/* ================= 23_nhan_vien_soat_ve.sql ================= */

PRINT N'>>> 23_nhan_vien_soat_ve.sql';
GO

/* =============================================================================
   23 - PHÂN QUYỀN "NHÂN VIÊN SOÁT VÉ"
   -----------------------------------------------------------------------------
   Trước đây chỉ có một role Admin (tài khoản cấu hình trong appsettings) làm được
   mọi việc: hủy đơn, hoàn tiền, đổi giá, xuất dữ liệu khách... và cả soát vé.

   Nay tách thêm role SoatVe:
       - Tài khoản trong bảng dbo.NhanVien (không phải tài khoản khách).
       - CHỈ vào được /soat-ve và các thao tác soát vé / thu tiền mặt.
       - KHÔNG vào được /admin (danh mục, giá, đơn hàng, báo cáo, hoàn tiền).

   Role vẫn đi trên cùng một cookie đăng nhập, phân quyền bằng
   [Authorize(Roles = "SoatVe,Admin")].

   Chạy:  sqlcmd -S . -E -I -d BusBooking -i 23_nhan_vien_soat_ve.sql
   ============================================================================= */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

GO

IF OBJECT_ID('dbo.NhanVien', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.NhanVien
    (
        MaNhanVien      INT IDENTITY(1,1) NOT NULL,
        TenDangNhap     VARCHAR(50)       NOT NULL,   -- không dấu, không khoảng trắng
        HoTen           NVARCHAR(100)     NOT NULL,
        SoDienThoai     VARCHAR(11)       NULL,
        MatKhauHash     VARCHAR(200)      NOT NULL,   -- PBKDF2 "{vòng}.{salt}.{hash}"
        TrangThai       BIT               NOT NULL CONSTRAINT DF_NhanVien_TrangThai DEFAULT (1),

        /* Khóa tạm sau nhiều lần sai — cùng cơ chế với tài khoản khách */
        SoLanSai        INT               NOT NULL CONSTRAINT DF_NhanVien_SoLanSai DEFAULT (0),
        KhoaDen         DATETIME2(0)      NULL,

        NgayTao         DATETIME2(0)      NOT NULL CONSTRAINT DF_NhanVien_NgayTao DEFAULT (SYSDATETIME()),
        LanDangNhapCuoi DATETIME2(0)      NULL,

        CONSTRAINT PK_NhanVien PRIMARY KEY CLUSTERED (MaNhanVien),
        CONSTRAINT UQ_NhanVien_TenDangNhap UNIQUE (TenDangNhap),
        CONSTRAINT CK_NhanVien_TenDangNhap CHECK (TenDangNhap NOT LIKE '%[^a-zA-Z0-9._-]%')
    );

    CREATE INDEX IX_NhanVien_TrangThai ON dbo.NhanVien (TrangThai);
    PRINT N'  + Đã tạo bảng NhanVien';
END
ELSE
    PRINT N'  = NhanVien đã tồn tại, bỏ qua.';
GO

PRINT N'23_nhan_vien_soat_ve.sql: xong.';
GO

GO


/* ================= 24_sp_nha_ghe_mui_gio.sql ================= */

PRINT N'>>> 24_sp_nha_ghe_mui_gio.sql';
GO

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

GO

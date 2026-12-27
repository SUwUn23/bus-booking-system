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

IF DB_ID(N'BusBooking') IS NULL
    CREATE DATABASE BusBooking;
GO
USE BusBooking;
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
